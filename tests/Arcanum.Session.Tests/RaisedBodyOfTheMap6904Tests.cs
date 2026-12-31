using Arcanum.Data.Characters;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>An NPC the map's data holds dead: its life record tells once it has one, as the original's dead test reads its damage alone (0x45D8D0, ledger LR12). Items are the synthetic seed's.</summary>
[TestClass]
public sealed class RaisedBodyOfTheMap6904Tests
{
    // An effect asks for an id of the map's data, so the seed's two critters get one here.
    private const string Corpse = "oid:corpse", Virgil = "oid:virgil";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionLifeTarget Body = SessionLifeTarget.Critter(Corpse, new LifeFacts(), LifeState.Unharmed with { HitPointDamage = LifeLimits.DeathHitPointDamage });

    private static SessionMapInventorySeed Bodies()
    {
        var seed = Seed();
        return seed with { Holders = [.. seed.Holders.Select(holder => holder.Entity is "corpse" or "virgil" ? holder with { Entity = "oid:" + holder.Entity } : holder)] };
    }

    private static GameSessionOwner Session()
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Bodies()).Failure);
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
        Assert.AreEqual(GameSessionFailure.None, loaded.AttachMapInventory(Exterior, Bodies()).Failure);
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

    // The timer of its load is the way a player gives a body a record without an effect: things put on it until it carries too much.
    [TestMethod]
    [DataRow(LifeLimits.DeathHitPointDamage, false)]
    [DataRow(LifeLimits.DeathHitPointDamage, true)]
    [DataRow(45, false)]
    [DataRow(45, true)]
    public void A_record_of_a_body_nobody_raised_still_has_it_dead(int stored, bool byLoad)
    {
        using var owner = Session();
        var body = SessionLifeTarget.Critter(Corpse, new LifeFacts(), LifeState.Unharmed with { HitPointDamage = stored });
        if (byLoad) owner.ScheduleNpcEncumbranceDrain(body, Exterior, 60_000);
        else Assert.AreEqual(GameSessionDisposition.Changed, owner.SetBlinded(owner.Version, body, true).Disposition);
        Assert.IsNotNull(owner.QueryLifeRecord(Corpse));
        Dead(true, owner, "recorded");
        using var loaded = Loaded(owner);
        Dead(true, loaded, "recorded and loaded");
    }

    // Gloves put on a body run their wield-on script on it, and an effect that lowers the maximum moves the stored damage with it.
    [TestMethod]
    [DataRow(LifeLimits.DeathHitPointDamage)]
    [DataRow(45, DisplayName = "a body that stores less than the damage of a death")]
    public void An_effect_that_lowers_the_maximum_of_a_body_leaves_it_dead(int stored)
    {
        using var owner = Session();
        var body = SessionLifeTarget.Critter(Corpse, new LifeFacts(), LifeState.Unharmed with { HitPointDamage = stored });
        var weak = new SessionEffectDefinition(125, [new(EffectAttributeKind.Special, 0, EffectChangeOperator.Add, -5)]);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, body, weak, EffectCause.Item).Disposition);
        Dead(true, owner, "weakened");
        using (var loaded = Loaded(owner)) Dead(true, loaded, "weakened and loaded");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LootItem(owner.Version, Corpse, "note", Accept).Disposition);
        Raise(owner);
        Dead(false, owner, "raised");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, body, weak, EffectCause.Item).Disposition);
        Dead(false, owner, "weakened alive");
    }

    [TestMethod]
    public void An_effect_that_lowers_the_maximum_of_one_the_session_killed_leaves_it_dead()
    {
        using var owner = Session();
        var virgil = SessionLifeTarget.Critter(Virgil, new LifeFacts(), LifeState.Unharmed);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.Kill(owner.Version, virgil).Disposition);
        var weak = new SessionEffectDefinition(125, [new(EffectAttributeKind.Special, 0, EffectChangeOperator.Add, -5)]);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, virgil, weak, EffectCause.Item).Disposition);
        Assert.IsTrue(owner.QueryNpcDead(Virgil));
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
