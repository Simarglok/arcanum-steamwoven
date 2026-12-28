using Arcanum.Presentation.Display;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

[TestClass]
public sealed class HdStartTests
{
    [TestMethod]
    public void The_launchers_value_decides_the_look_and_Off_gives_no_switch()
    {
        Assert.AreEqual(new HdStart(VisualProfile.Legacy, false, false), HdStart.Choose(false, null, null));
        Assert.AreEqual(new HdStart(VisualProfile.Legacy, false, false), HdStart.Choose(false, " ", " "));
        Assert.AreEqual(new HdStart(VisualProfile.Hd, true, false), HdStart.Choose(true, null, null));
    }

    [TestMethod]
    public void The_developers_environment_names_the_look_and_keeps_the_switch()
    {
        Assert.AreEqual(new HdStart(VisualProfile.Hd, true, true), HdStart.Choose(false, " HD ", null));
        Assert.AreEqual(new HdStart(VisualProfile.Legacy, true, true), HdStart.Choose(true, "legacy", "/pack"));
        Assert.AreEqual(new HdStart(VisualProfile.Hd, true, true), HdStart.Choose(false, null, "/pack"));
        Assert.IsNull(HdStart.Choose(true, "sepia", null));
    }
}
