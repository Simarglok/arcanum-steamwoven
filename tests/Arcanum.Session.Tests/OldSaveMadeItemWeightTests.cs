using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4047 (IV113, IV127): made items recorded while no weight source was attached (saves from before ARC-SCRIPT-4040) read the prototype's weight and
// complexity once the source is attached, in the hero's pack and in an NPC's list. Over synthetic prototypes.
[TestClass]
public sealed class OldSaveMadeItemWeightTests
{
    private const string Guard = "oid:guard";
    private const int Proto = 5701, Plain = 5702;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Helm = new(SessionItemType.Armor, Proto, 3800, 33800);
    private static readonly SessionItemKind Cap = new(SessionItemType.Armor, Plain, 3801, 33801);

    private static SessionItemWeight? Source(int prototype) => prototype switch { Proto => new SessionItemWeight(100, 0, 40), Plain => new SessionItemWeight(7), _ => null };

    [TestMethod]
    public void A_made_item_recorded_without_a_weight_source_reads_the_prototype_after_a_restore()
    {
        using var old = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, old.AttachMapInventory(Exterior, new SessionMapInventorySeed([new(Guard, SessionHolderKind.Npc, false, false, [], [])], [])).Failure);
        var mine = old.CreateItemForHero(old.Version, Helm, Accept).Item!;
        var other = old.CreateItemForHero(old.Version, Cap, Accept).Item!;
        var held = old.CreateItemForHero(old.Version, Helm, Accept).Item!;
        Assert.AreEqual(GameSessionFailure.None, old.GiveItemToNpc(old.Version, Guard, held, Accept).Failure);
        Assert.IsNull(old.QueryItemWeight(mine), "no source was attached: the old record has no row");
        var text = GameSessionSnapshotCodec.Encode(old.Capture());

        using var restored = Restore(Decode(text));
        Assert.IsNull(restored.QueryItemWeight(mine));
        var before = restored.QueryHeroCarry()!.Weight;
        restored.AttachItemWeights(Source);
        Assert.AreEqual(new SessionItemWeight(100, 0, 40), restored.QueryItemWeight(mine));
        Assert.AreEqual(new SessionItemWeight(100, 0, 40), restored.QueryItemWeight(held), "an NPC's item too");
        Assert.AreEqual(new SessionItemWeight(7), restored.QueryItemWeight(other));
        Assert.AreEqual(before + 107, restored.QueryHeroCarry()!.Weight);
        Assert.AreEqual(40, restored.QueryMadeItems().First(item => item.Entity == mine).Complexity);
        Assert.AreEqual(40, restored.QueryNpcInventory(Guard).Single().Complexity);

        // The backfill is stable and the result saves and restores like any other.
        restored.AttachItemWeights(Source);
        var again = GameSessionSnapshotCodec.Encode(restored.Capture());
        using var second = Restore(Decode(again));
        Assert.AreEqual(again, GameSessionSnapshotCodec.Encode(second.Capture()));
    }

    [TestMethod]
    public void A_recorded_weight_row_stays_as_saved()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        owner.AttachItemWeights(_ => new SessionItemWeight(30, 0, 5));
        var made = owner.CreateItemForHero(owner.Version, Helm, Accept).Item!;
        owner.AttachItemWeights(Source);
        Assert.AreEqual(new SessionItemWeight(30, 0, 5), owner.QueryItemWeight(made));
    }
}

// ARC-SCRIPT-4047: weighted created ground items beyond the hero's and NPCs' budget (a save may hold 8192 created items) still save and restore, and a backfill adds no row the decoder refuses.
[TestClass]
public sealed class CreatedItemWeightRowBudgetTests
{
    private const int Count = GameSessionLimits.PolicyMaxPcItems + GameSessionLimits.PolicyMaxNpcItems + 5;
    private static readonly SessionItemKind Herb = new(SessionItemType.Armor, 5701, 3800, 33800);

    [TestMethod]
    public void More_weight_rows_than_the_hero_and_npc_budget_save_and_restore_after_a_backfill()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = null }).Owner!;
        var open = new CreatedItemsStateTests.OpenMap();
        for (var i = 0; i < Count; i++)
            Assert.AreEqual(GameSessionDisposition.Changed, owner.CreateGroundItem(owner.Version, Herb, Exterior, new(10 + i % 70 * 64, 10 + i / 70 * 64), open).Disposition, i.ToString());
        owner.AttachItemWeights(prototype => prototype == 5701 ? new SessionItemWeight(3) : null);
        owner.AttachItemWeights(prototype => prototype == 5701 ? new SessionItemWeight(3) : null);
        Assert.AreEqual(Count, owner.QueryPlacedItems().Count(item => owner.QueryItemWeight(item.Entity) is { Weight: 3 }));
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }
}
