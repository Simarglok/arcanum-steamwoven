using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.NpcPickPocketStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-AI-5088 (ledger PP6): the victim PC's "item stolen" mark (critter flags 2 bit 0x01), set by an NPC thief's steal that moved coins,
// kept in the save (schema 112) and cleared by the PC's own inventory open (0x5727B0).
[TestClass]
public sealed class ItemStolenMarkStateTests
{
    // A master thief against a victim with no perception: the first draws that succeed move coins.
    private static SessionNpcPickPocketResult Rob(GameSessionOwner owner, string victim)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            var result = owner.PickPocketByNpc(owner.Version, Steal(victim, 20, SkillTraining.Master) with { Perception = 0 });
            if (result.Moved > 0) return result;
        }
        Assert.Fail("no steal moved coins");
        return default!;
    }

    [TestMethod]
    public void AStealThatMovedCoinsFromTheHeroSetsTheMarkAndAFailedOneDoesNot()
    {
        using var owner = Owner();
        Assert.IsFalse(owner.QueryHeroItemStolen());
        var failed = owner.PickPocketByNpc(owner.Version, Steal(SessionSpellCaster.Hero, 0, SkillTraining.None) with { Perception = 14 });
        Assert.AreEqual(0, failed.Moved);
        Assert.IsFalse(owner.QueryHeroItemStolen(), "nothing moved: no mark");
        Rob(owner, SessionSpellCaster.Hero);
        Assert.IsTrue(owner.QueryHeroItemStolen());
    }

    [TestMethod]
    public void AStealFromAnNpcLeavesTheHeroUnmarked()
    {
        using var owner = Owner();
        Rob(owner, "merchant");
        Assert.IsFalse(owner.QueryHeroItemStolen());
    }

    [TestMethod]
    public void TheMarkSurvivesASaveAndTheInventoryOpenClearsItOnce()
    {
        using var owner = Owner();
        Rob(owner, SessionSpellCaster.Hero);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.IsTrue(restored.QueryHeroItemStolen());
        Assert.AreEqual(GameSessionDisposition.Rejected, restored.ClearHeroItemStolen(restored.Version with { Revision = restored.Version.Revision + 1 }).Disposition, "a stale version clears nothing");
        Assert.IsTrue(restored.QueryHeroItemStolen());
        Assert.AreEqual(GameSessionDisposition.Changed, restored.ClearHeroItemStolen(restored.Version).Disposition);
        Assert.IsFalse(restored.QueryHeroItemStolen());
        Assert.AreEqual(GameSessionDisposition.NoChange, restored.ClearHeroItemStolen(restored.Version).Disposition);
        using var again = Restore(Decode(GameSessionSnapshotCodec.Encode(restored.Capture())));
        Assert.IsFalse(again.QueryHeroItemStolen());
    }

    [TestMethod]
    public void ASchema111SaveIsUpgradedWithTheMarkClear()
    {
        using var owner = Owner();
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        StringAssert.Contains(text, ",\"itemStolen\":false");
        var old = text.BeforeKeyRings().Replace("\"schemaVersion\":116", "\"schemaVersion\":111", StringComparison.Ordinal).Replace(",\"npcWornLight\":[]", "", StringComparison.Ordinal).Replace(",\"itemStolen\":false", "", StringComparison.Ordinal).Replace(NoSpellCollege + NoHeroOffset, "", StringComparison.Ordinal);
        using var upgraded = Restore(Decode(old));
        Assert.IsFalse(upgraded.QueryHeroItemStolen());
    }

    [TestMethod]
    public void TheMarkCanBeSetOnceAndNotWithoutAHero()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MarkHeroItemStolen(owner.Version).Disposition);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.MarkHeroItemStolen(owner.Version).Disposition);
        Assert.IsTrue(owner.QueryHeroItemStolen());
    }
}
