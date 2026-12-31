using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>The numbers on the hero's key ring and how they are saved (ledger LB20, schema 117); an older save's key list becomes a ring. Key numbers are invented.</summary>
[TestClass]
public sealed class HeroKeyStateTests
{
    private static GameSessionOwner Owner(bool hero = true)
    {
        var result = GameSessionOwner.Create(Descriptor() with { Hero = hero ? HeroStateTests.HalfElf() : null });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return result.Owner!;
    }

    [TestMethod]
    public void Keys_are_appended_in_order_and_a_number_held_already_is_added_again()
    {
        using var owner = Owner();
        Assert.AreEqual(0, owner.QueryHeroKeys()!.Count);
        Assert.AreEqual(GameSessionFailure.KeysUnavailable, owner.AddHeroKey(owner.Version, 3).Failure, "a new hero holds no ring");
        var ring = GiveRing(owner);
        Assert.AreEqual(0, owner.QueryHeroKeys()!.Count);
        foreach (var invalid in new[] { -1, int.MinValue })
            Assert.AreEqual(GameSessionFailure.InvalidKey, owner.AddHeroKey(owner.Version, invalid).Failure, $"key {invalid}");
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.AddHeroKey(owner.Version with { Revision = 5 }, 3).Failure);
        var before = owner.Version.Revision;
        Assert.AreEqual((GameSessionDisposition.Changed, before + 1), (owner.AddHeroKey(owner.Version, 30).Disposition, owner.Version.Revision), "one revision");
        foreach (var key in new[] { 4, 30, 0 }) Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroKey(owner.Version, key).Disposition);
        CollectionAssert.AreEqual(new[] { 30, 4, 30, 0 }, owner.QueryHeroKeys()!.ToArray(), "stored order, not sorted, repeats kept");
        CollectionAssert.AreEqual(owner.QueryHeroKeys()!.ToArray(), owner.QueryRingKeys(ring).ToArray());
    }

    [TestMethod]
    public void A_session_without_a_hero_has_no_key_ring_and_the_list_is_bounded()
    {
        using var noHero = Owner(hero: false);
        Assert.IsNull(noHero.QueryHeroKeys());
        Assert.AreEqual(GameSessionFailure.KeysUnavailable, noHero.AddHeroKey(noHero.Version, 3).Failure);
        using var owner = Owner();
        GiveRing(owner, [.. Enumerable.Range(0, SessionStoryLimits.MaxKeys)]);
        Assert.AreEqual(GameSessionFailure.KeyRingFull, owner.AddHeroKey(owner.Version, 1).Failure);
        Assert.AreEqual(SessionStoryLimits.MaxKeys, owner.QueryHeroKeys()!.Count);
    }

    [TestMethod]
    public void The_keys_survive_the_snapshot_and_a_damaged_list_is_refused()
    {
        using var owner = Owner();
        var ring = GiveRing(owner, 12, 5);
        var saved = GameSessionSnapshotCodec.Encode(owner.Capture());
        var rings = $"\"keyRings\":[{{\"entity\":\"{ring}\",\"keys\":[12,5]}}]";
        StringAssert.Contains(saved, "," + rings + "}");
        using var restored = Restore(Decode(saved));
        CollectionAssert.AreEqual(new[] { 12, 5 }, restored.QueryHeroKeys()!.ToArray());
        Assert.AreEqual(saved, GameSessionSnapshotCodec.Encode(restored.Capture()), "canonical");

        void Fails(string damaged, SnapshotDecodeFailure failure, string path)
        {
            var result = GameSessionSnapshotCodec.TryDecode(damaged);
            Assert.AreEqual((failure, "$.inventory.keyRings" + path), (result.Failure, result.Path));
        }
        Fails(saved.Replace("[12,5]", "[12,-5]"), SnapshotDecodeFailure.OutOfRange, "[0].keys[1]");
        Fails(saved.Replace("[12,5]", "[\"12\"]"), SnapshotDecodeFailure.WrongType, "[0].keys[0]");
        Fails(saved.Replace("[12,5]", "[]"), SnapshotDecodeFailure.NotCanonical, "[0].keys");
        Fails(saved.Replace("," + rings, ""), SnapshotDecodeFailure.MissingField, "");
        Fails(saved.Replace("[12,5]", "[" + string.Join(",", Enumerable.Range(0, SessionStoryLimits.MaxKeys + 1)) + "]"), SnapshotDecodeFailure.BudgetExceeded, "[0].keys");
        // Numbers under the name of an item that is no ring.
        var charm = owner.CreateItemForHero(owner.Version, new(SessionItemType.Generic, 15001, 9500, 31000), _ => SessionInsertVerdict.Accepted).Item!;
        var wrong = GameSessionSnapshotCodec.Encode(owner.Capture()).Replace(rings, rings.Replace(ring, charm));
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, GameSessionOwner.Restore(Decode(wrong), RestoreOptions()).Failure);
    }

    // The present save as schema 116 wrote it: the key list in the story, no ring.
    private static string Older(GameSessionOwner owner, params int[] keys) =>
        GameSessionSnapshotCodec.Encode(owner.Capture()).BeforeKeyRings().Replace("\"heroKeys\":[]", $"\"heroKeys\":[{string.Join(',', keys)}]", StringComparison.Ordinal);

    [TestMethod]
    public void An_older_saves_key_list_becomes_a_ring_in_the_bag_with_every_key()
    {
        using var owner = Owner();
        var charm = owner.CreateItemForHero(owner.Version, new(SessionItemType.Generic, 15001, 9500, 31000), _ => SessionInsertVerdict.Accepted).Item!;
        using var older = Restore(Decode(Older(owner, 30, 4, 30)));
        // The client gives the sizes of the pictures after every load, which lays the waiting items.
        older.AttachItemArtSizes((_, _) => (32, 32));
        CollectionAssert.AreEqual(new[] { 30, 4, 30 }, older.QueryHeroKeys()!.ToArray(), "every key in its order");
        var ring = older.QueryMadeItems().Single(item => item.Kind.Type == SessionItemType.KeyRing);
        Assert.AreEqual(RingKind, ring.Kind);
        Assert.AreNotEqual(charm, ring.Entity, "a number no other item has");
        Assert.IsTrue(older.QueryHeroGrid().Items.Any(item => item.Entity == ring.Entity), "it lies in the first free place");
        foreach (var held in owner.QueryHeroGrid().Items) CollectionAssert.Contains(older.QueryHeroGrid().Items.ToArray(), held, "nothing else moved");
        // Saved again it is a ring like any other, and the next new item takes the next number.
        var text = GameSessionSnapshotCodec.Encode(older.Capture());
        using var again = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(again.Capture()));
        Assert.AreNotEqual(ring.Entity, GiveRing(again));
    }

    [TestMethod]
    public void An_older_save_without_keys_gets_no_ring()
    {
        using var owner = Owner();
        using var older = Restore(Decode(Older(owner)));
        Assert.AreEqual((0, 0), (older.QueryHeroKeys()!.Count, older.QueryMadeItems().Count));
        Assert.AreEqual(GameSessionSnapshotCodec.Encode(owner.Capture()), GameSessionSnapshotCodec.Encode(older.Capture()));
    }

    [TestMethod]
    public void A_ring_from_an_older_save_that_finds_no_room_waits_and_its_keys_work()
    {
        using var owner = Owner();
        owner.AttachItemArtSizes((_, _) => (32, 32));
        while (owner.CreateItemForHero(owner.Version, new(SessionItemType.Generic, 15001, 9500, 31000), _ => SessionInsertVerdict.Accepted).Verdict == SessionInsertVerdict.Accepted) { }
        var full = owner.QueryHeroGrid().Items;
        using var older = Restore(Decode(Older(owner, 12)));
        older.AttachItemArtSizes((_, _) => (32, 32));
        CollectionAssert.AreEqual(full.ToArray(), older.QueryHeroGrid().Items.ToArray(), "nothing was pushed out");
        Assert.AreEqual(1, older.QueryHeroGrid().Unplaced.Count);
        CollectionAssert.AreEqual(new[] { 12 }, older.QueryHeroKeys()!.ToArray());
        Assert.AreEqual(Arcanum.Simulation.Locks.OpenAttempt.Opens, older.AttemptOpen(new(Exterior, "sector:1:7"), new(Arcanum.Simulation.Locks.OpenableKind.Portal, Arcanum.Simulation.Locks.LockRules.LockedBit, 12, 0), false));
    }
}
