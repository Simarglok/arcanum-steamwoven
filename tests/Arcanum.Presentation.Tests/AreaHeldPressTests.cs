using Arcanum.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-5430: the press state of the sheet's buttons (0x4FF5A0, 0x538220).</summary>
[TestClass]
public sealed class AreaHeldPressTests
{
    // 1 and 2 are push buttons, 10 and 11 a radio group, 20 a hover region.
    private static AreaHeldPress<int> Make() => new(hit => hit < 10 ? AreaPressKind.Push : hit < 20 ? AreaPressKind.Radio : AreaPressKind.None);

    [TestMethod]
    public void AHeldPushButtonRepeatsPast250MillisecondsFromItsLastRecord()
    {
        var press = Make();
        Assert.AreEqual(1, press.Press(1, 1000));
        Assert.IsNull(press.Poll(1, 1250));
        Assert.AreEqual(1, press.Poll(1, 1251));
        Assert.IsNull(press.Poll(1, 1501));
        // A late frame gives one repeat and restarts the count.
        Assert.AreEqual(1, press.Poll(1, 3000));
        Assert.IsNull(press.Poll(1, 3001));
        Assert.AreEqual(1, press.Release(1));
        Assert.IsNull(press.Poll(1, 9000));
        Assert.IsFalse(press.Down);
    }

    [TestMethod]
    public void OffTheHeldButtonNothingIsPressedAndTheTimerRunsOn()
    {
        var press = Make();
        press.Press(1, 0);
        Assert.IsNull(press.Poll(null, 251));
        Assert.IsNull(press.Poll(2, 502));
        Assert.IsNull(press.Poll(10, 753));
        Assert.AreEqual(1, press.Held);
        Assert.IsNull(press.Poll(1, 1003), "the missed repeats moved the stamp");
        Assert.AreEqual(1, press.Poll(1, 1004));
        Assert.IsNull(press.Release(2));
        Assert.IsNull(press.Held);
    }

    [TestMethod]
    public void APressOnNothingOrARadioTakesTheButtonDraggedOnto()
    {
        var press = Make();
        Assert.IsNull(press.Press(null, 0));
        Assert.AreEqual(1, press.Poll(1, 251));
        Assert.AreEqual(1, press.Held);
        press.Release(1);
        Assert.IsNull(press.Press(20, 300));
        Assert.IsNull(press.Held);
        press.Drop();
        Assert.AreEqual(10, press.Press(10, 1000));
        Assert.IsNull(press.Held, "a radio member is never held");
        Assert.AreEqual(2, press.Poll(2, 1251));
        Assert.AreEqual(2, press.Release(2));
    }

    [TestMethod]
    public void AForgottenButtonLetsTheNextRepeatPressAndADropEndsTheHold()
    {
        var press = Make();
        press.Press(1, 0);
        press.Forget();
        Assert.IsNull(press.Poll(2, 250));
        Assert.AreEqual(2, press.Poll(2, 251));
        press.Forget();
        Assert.IsNull(press.Release(2), "no release event for a button that is gone");
        press.Press(1, 1000);
        press.Drop();
        Assert.IsNull(press.Poll(1, 5000));
        Assert.IsNull(press.Release(1));
    }

    [TestMethod]
    public void ADueRepeatIsReportedEvenWhenItPressesNothing()
    {
        var press = Make();
        press.Press(1, 0);
        Assert.IsNull(press.Poll(null, 250, out var recorded));
        Assert.IsFalse(recorded);
        Assert.IsNull(press.Poll(null, 251, out recorded));
        Assert.IsTrue(recorded, "a held arrow off its place: the raw record still reaches the scroll bar's track");
        press.Release(null);
        Assert.IsNull(press.Poll(1, 9000, out recorded));
        Assert.IsFalse(recorded);
    }
}
