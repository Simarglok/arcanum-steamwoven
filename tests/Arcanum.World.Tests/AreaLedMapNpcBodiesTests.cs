using System.Runtime.CompilerServices;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

[TestClass]
public sealed class AreaLedMapNpcBodiesTests
{
    // ARC-DEV-4738: the set is kept by the session it was built over, so a host that replaces the session forgets it or the replaced one stays alive.
    [TestMethod]
    public void A_forgotten_set_holds_no_session()
    {
        var bodies = new AreaLedMapNpcBodies();
        var session = BuildFor(bodies);
        bodies.Forget();
        for (var attempt = 0; attempt < 3 && session.IsAlive; attempt++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        Assert.IsFalse(session.IsAlive, "the session the led set was built over is still held");
        GC.KeepAlive(bodies);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference BuildFor(AreaLedMapNpcBodies bodies)
    {
        var clock = new ProfileBinding(1, AreaAmbientDriver.ClockPolicy, AreaAmbientDriver.ClockSourceRevision, new string('a', 64), new string('c', 64), 1885, 15);
        var session = AreaTransitionCoordinator.CreateSession(clock, Guid.NewGuid(), Guid.NewGuid(), new AreaStepCell(92928, 82560), 1).Owner
            ?? throw new AssertFailedException("session");
        var rows = new AreaInventoryMap(1, new([], []), new Dictionary<string, AreaObjectRecord>());
        Assert.AreEqual(0, bodies.Entities(session, 1, rows, []).Count);
        return new WeakReference(session);
    }
}
