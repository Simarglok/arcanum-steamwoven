using GamepadLab.Core;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class CameraFollowTests
{
    private static readonly CameraBounds Bounds = new(new(0, 0), new(4000, 4000), new(200, 200), 1);
    private static readonly Vec2 Hero = new(1000, 1000), Walked = new(1300, 1100);

    [TestMethod]
    public void ResetCentresOnceAndAWalkWithoutTheStickLeavesTheView()
    {
        var follow = new CameraFollowEngine();
        var reset = follow.ResetCentered(Hero, Bounds);
        Assert.AreEqual(Hero, reset.Center);
        var walked = follow.Update(reset.State, Walked, reset.Center, default, Bounds, actorActive: false, manualActive: false);
        Assert.AreEqual(Hero, walked.Center);
    }

    [TestMethod]
    public void TheStickFollowsAfterAResetUntilAPointerPress()
    {
        var follow = new CameraFollowEngine();
        var stick = follow.Update(follow.ResetCentered(Hero, Bounds).State, Walked, Hero, default, Bounds, actorActive: true, manualActive: false);
        Assert.AreEqual(Walked, stick.Center);
        var released = follow.Update(stick.State, Hero, stick.Center, default, Bounds, actorActive: false, manualActive: false);
        Assert.AreEqual(Hero, released.Center, "the released stick's last step is still followed");
        var mouse = follow.Update(follow.EndStickFollow(released.State), Walked, released.Center, default, Bounds, actorActive: false, manualActive: false);
        Assert.AreEqual(Hero, mouse.Center);
    }

    [TestMethod]
    public void APointerPressKeepsAPannedView()
    {
        var manual = new CameraFollowState(CameraMode.Manual, true, false);
        Assert.AreEqual(manual, new CameraFollowEngine().EndStickFollow(manual));
    }
}
