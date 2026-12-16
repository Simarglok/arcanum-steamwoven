using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4446: the rule of a standing AI host's life (<see cref="AreaAiHostSlot"/>) without a host; the built and rebound life is the opt-in quest scenario's.</summary>
[TestClass]
public sealed class AreaAiHostSlotTests
{
    [TestMethod]
    public void A_slot_without_a_host_keeps_nothing_through_an_unbinding()
    {
        var slot = new AreaAiHostSlot();
        Assert.IsNull(slot.Host);
        Assert.IsFalse(slot.SurvivesUnbind(windowMove: true, shown: null));
        Assert.IsFalse(slot.SurvivesUnbind(windowMove: false, shown: null));
        Assert.AreEqual((0, 0), (slot.Builds, slot.Rebinds));
    }

    [TestMethod]
    public void A_dropped_slot_keeps_no_stamp_that_would_hold_a_replaced_session()
    {
        var slot = new AreaAiHostSlot { Stamp = new AreaAiHostStamp(null!, 1, null, "") };
        slot.Drop();
        Assert.IsNull(slot.Stamp);
    }
}
