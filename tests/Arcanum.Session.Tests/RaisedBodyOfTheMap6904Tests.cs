using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>An NPC the map's data holds dead: its life record tells once it has one, as the original's dead test reads its damage alone (0x45D8D0, ledger LR12). Items are the synthetic seed's.</summary>
[TestClass]
public sealed class RaisedBodyOfTheMap6904Tests
{
    private const string Corpse = "corpse";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionLifeTarget Body = SessionLifeTarget.Critter(Corpse, new LifeFacts(), LifeState.Unharmed with { HitPointDamage = LifeLimits.DeathHitPointDamage });

    private static GameSessionOwner Session()
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        return owner;
    }

    private static void Raise(GameSessionOwner owner) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Heal(owner.Version, Body, new LifeHeal { Full = true, Resurrect = true }).Disposition);

    // Every answer of the session about the body: the two dead tests, the holder alone, by identity and in the map's list.
    private static void Dead(bool dead, GameSessionOwner owner, string when)
    {
        Assert.AreEqual(dead, owner.QueryNpcDead(Corpse), $"{when}: the dead test");
        Assert.AreEqual(dead, owner.QueryNpcDeadByLife(Corpse), $"{when}: by life");
        Assert.AreEqual(dead, owner.QueryMapHolder(Exterior, Corpse)!.Dead, $"{when}: the holder");
        Assert.AreEqual(dead, owner.QueryNpcHolder(Corpse)!.Value.Holder.Dead, $"{when}: the holder by identity");
        Assert.AreEqual(dead, owner.QueryMapInventory(Exterior)!.Holders.Single(holder => holder.Entity == Corpse).Dead, $"{when}: the map's list");
    }

    private static GameSessionOwner Loaded(GameSessionOwner owner)
    {
        var loaded = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(GameSessionFailure.None, loaded.AttachMapInventory(Exterior, Seed()).Failure);
        return loaded;
    }

    [TestMethod]
    public void It_is_dead_until_a_raise_alive_after_it_and_dead_again_after_a_new_death()
    {
        using var owner = Session();
        Dead(true, owner, "before the raise");
        using (var loaded = Loaded(owner)) Dead(true, loaded, "loaded before the raise");
        Raise(owner);
        Dead(false, owner, "raised");
        using (var loaded = Loaded(owner)) Dead(false, loaded, "loaded after the raise");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, Body).Disposition);
        Dead(true, owner, "killed again");
        using (var loaded = Loaded(owner)) Dead(true, loaded, "loaded after the new death");
    }

    [TestMethod]
    public void A_record_of_a_body_nobody_raised_still_has_it_dead()
    {
        using var owner = Session();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetBlinded(owner.Version, Body, true).Disposition);
        Assert.IsNotNull(owner.QueryLifeRecord(Corpse));
        Dead(true, owner, "blinded");
    }

    [TestMethod]
    public void The_raised_one_is_looted_no_more_and_the_lists_kept_of_it_are_read_again()
    {
        using var owner = Session();
        var version = owner.QueryHolderListVersion();
        Raise(owner);
        Assert.AreNotEqual(version, owner.QueryHolderListVersion(), "a list kept by this number showed it dead");
        Assert.AreEqual(GameSessionFailure.HolderNotLootable, owner.LootItem(owner.Version, Corpse, "note", Accept).Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, Body).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LootItem(owner.Version, Corpse, "note", Accept).Disposition);
    }
}
