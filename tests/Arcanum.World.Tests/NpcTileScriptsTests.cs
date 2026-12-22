using Arcanum.Data.Traversal;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-4322: the queue of the NPC tile-script notices (the pass that runs them needs a map-transfer table and is covered by the scenario kit's real-data tests). Invented names, no original data.</summary>
[TestClass]
public sealed class NpcTileScriptsTests
{
    [TestMethod]
    public void QueueKeepsOrderHeldFlagAndHomeMap()
    {
        var queue = new NpcTileScripts();
        queue.Queue("a", null, new(1, 2));
        queue.Queue("b", 7, new(3, 4), held: true);
        CollectionAssert.AreEqual(new[] { "a", "b" }, queue.Pending.Select(n => n.Npc).ToArray());
        Assert.AreEqual(7, queue.Pending.Last().HomeMap);
        Assert.IsTrue(queue.Pending.Last().Held);
        queue.Clear();
        Assert.AreEqual(0, queue.Count);
    }

    [TestMethod]
    public void QueueKeepsTheBodyFlagOfAMovedCorpse()
    {
        var queue = new NpcTileScripts();
        queue.Queue("a", null, new(1, 2));
        queue.Queue("b", null, new(3, 4), body: true);
        CollectionAssert.AreEqual(new[] { false, true }, queue.Pending.Select(n => n.Body).ToArray());
    }

    [TestMethod]
    public void QueueDropsTheOldestPast256()
    {
        var queue = new NpcTileScripts();
        for (var i = 0; i < 300; i++) queue.Queue("n" + i, null, new(i, 0));
        Assert.AreEqual(256, queue.Count);
        Assert.AreEqual("n44", queue.Pending.First().Npc);
        Assert.AreEqual("n299", queue.Pending.Last().Npc);
    }

    [TestMethod]
    public void RunWithoutATableConsumesTheNoticesAndChangesNothing()
    {
        var queue = new NpcTileScripts();
        queue.Queue("a", null, new(1, 2));
        Assert.IsFalse(queue.Run(null, new NeverOpen()));
        Assert.AreEqual(0, queue.Count);
    }

    private sealed class NeverOpen : ITileScriptLive
    {
        public bool ConversationOpen => false;
        public void BeforeHeroEntry(MapEntry step) { }
        public void HeroEntered(MapEntry step, AreaMapUseResult entered, bool transferQueued) { }
        public void HeroScriptDone(AreaMapTransfers transfers) { }
        public void HeroSectorEntered(MapEntry step, AreaMapUseResult sector, bool transferQueued) { }
        public void RunFollowersNewSector() { }
        public void TransferQueued() { }
        public void CompanionRan(AreaCompanion companion, AreaStepCell cell, AreaScriptedUse ran) { }
        public void NpcRan(string npc, int? homeMap, AreaStepCell at, AreaScriptedUse ran) { }
        public bool NpcGoneOrDead(string npc, bool carried) => false;
    }
}
