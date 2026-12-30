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

    // An NPC that left stays in the set, so what a host compares tells its standing too: its leave and its second join each build the group again.
    [TestMethod]
    public void The_signature_follows_the_standing_of_an_npc_that_stays_in_the_set()
    {
        const string npc = "map:1:1:0";
        using var session = ConversationSessionFixture.CreateWithHero(1);
        string[] entities = [npc];
        var free = AreaLedMapNpcBodies.Signature(session, entities);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        var led = AreaLedMapNpcBodies.Signature(session, entities);
        Assert.AreNotEqual(free, led, "it joined");
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, npc, new(Force: true)).Disposition);
        Assert.AreEqual(free, AreaLedMapNpcBodies.Signature(session, entities), "it left");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition);
        Assert.AreEqual(led, AreaLedMapNpcBodies.Signature(session, entities), "it joined again");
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
