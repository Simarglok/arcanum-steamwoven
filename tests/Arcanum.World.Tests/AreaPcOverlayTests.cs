using Arcanum.Data.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4325: the hero's shared occupancy overlay with nothing bound (a live side before its session, hosts or map exist): no overlay, nothing removed, nobody dead, and a companion's overlay passes through unchanged.</summary>
[TestClass]
public sealed class AreaPcOverlayTests
{
    private sealed class Unbound : IPcOccupancyLive
    {
        public Arcanum.Session.GameSessionOwner? Session => null;
        public AreaGridSession? Grid => null;
        public int Map => 0;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => null;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => null;
    }

    [TestMethod]
    public void An_unbound_overlay_is_empty()
    {
        var overlay = new AreaPcOverlay(new Unbound());
        var key = new AreaObjectKey("source", 7, AreaSourceKind.Static, 1, 0, 0L, "id", 10);
        Assert.IsNull(overlay.Pc());
        Assert.AreEqual(0, overlay.Removed().Count);
        Assert.IsFalse(overlay.IsRemoved(key));
        Assert.AreEqual(0, overlay.SwitchedOnNpcs().Count);
        Assert.IsFalse(overlay.CritterDead(key));
        Assert.IsFalse(overlay.HoldsMovers);
        var companion = AreaOccupancy.None;
        Assert.AreSame(companion, overlay.ForCompanion(companion));
    }
}
