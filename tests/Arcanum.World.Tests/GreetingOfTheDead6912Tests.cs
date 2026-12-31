using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.GreetingPlayerStates6903Tests;

namespace Arcanum.World.Tests;

/// <summary>Who greets with the line of the dead (0x419260, ledger RG4: hit points at 0 or below): the session's dead test tells, so one the map's data holds dead does and a raised one does not.</summary>
[TestClass]
public sealed class GreetingOfTheDead6912Tests
{
    private const string Dead = "N1500";

    private static SessionLifeTarget Life(TalkWorld world, int script, int damage = 0) =>
        SessionLifeTarget.Critter(Entity(world, script), new LifeFacts(), LifeState.Unharmed with { HitPointDamage = damage });

    private static string Entity(TalkWorld world, int script) => AreaConversationState.EntityId(world.Speaker(script).Row);

    private static void Raise(TalkWorld world, SessionLifeTarget target) =>
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Heal(world.Session.Version, target, new LifeHeal { Full = true, Resurrect = true }).Disposition);

    // Both speakers lie dead on the map from the start: the session holds no life record of them, so no death time either.
    private static void BodiesOfTheMap(TalkWorld world) => Assert.AreEqual(GameSessionFailure.None, world.Session.AttachMapInventory(new(world.Speaker(Greeter).Row.Key.RuntimeMap),
        new([.. new[] { Greeter, SlotsOff }.Select(script => new SessionSeedHolder(Entity(world, script), SessionHolderKind.Npc, true, false, [], []))], [])).Failure);

    [TestMethod]
    public void One_killed_and_raised_greets_like_a_living_one() => On(world =>
    {
        Assert.AreEqual((Neutral, false), world.Talk());
        var life = Life(world, Greeter);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, life).Disposition);
        Assert.AreEqual(Dead, world.Talk().Line, "killed");
        Raise(world, life);
        Assert.IsNotNull(world.Session.QueryLifeRecord(Entity(world, Greeter))?.DeathTimeMs, "the raise keeps the time of the death");
        Assert.AreEqual((Neutral, false), world.Talk(), "raised");
        world.Flag(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag);
        Assert.AreEqual(("L22000", true), world.Talk(), "and sees the state of the player");
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, life).Disposition);
        Assert.AreEqual(Dead, world.Talk().Line, "killed again");
    });

    [TestMethod]
    public void One_the_maps_data_holds_dead_says_the_line_of_the_dead_until_it_is_raised() => On(world =>
    {
        BodiesOfTheMap(world);
        Assert.IsNull(world.Session.QueryLifeRecord(Entity(world, Greeter)));
        Assert.AreEqual(Dead, world.Talk().Line);
        Raise(world, Life(world, Greeter, LifeLimits.DeathHitPointDamage));
        Assert.AreEqual((Neutral, false), world.Talk(), "raised");
    });

    [TestMethod]
    public void The_generic_greeting_of_a_body_of_the_map_is_the_line_of_the_dead() => On(world =>
    {
        BodiesOfTheMap(world);
        var start = world.Host.Begin(world.Speaker(SlotsOff));
        Assert.AreEqual((AreaConversationStartStatus.GenericGreeting, Dead), (start.Status, start.GreetingLine), start.Detail);
    });

    // Poison lowers the maximum under the damage carried alive: no death runs, so nothing marks this one dead.
    [TestMethod]
    public void One_whose_maximum_fell_under_its_damage_is_dead() => On(world =>
    {
        var session = world.Session;
        var life = Life(world, Greeter);
        session.NpcLifeTarget = entity => entity == life.Entity ? life : null;
        var max = session.QueryLife(life).View!.Status.MaxHitPoints;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = max - 1 }).Disposition);
        Assert.AreEqual((Neutral, false), world.Talk(), "one hit point left");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetPoisonLevel(session.Version, life, 500).Disposition);
        Assert.IsFalse(session.QueryNpcDead(life.Entity!), "no death ran, so no mark");
        Assert.AreEqual(Dead, world.Talk().Line);
    });

    [TestMethod]
    public void An_unconscious_one_is_not_dead() => On(world =>
    {
        var life = Life(world, Greeter);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ApplyDamage(world.Session.Version, life, new LifeDamage { Fatigue = 1000 }).Disposition);
        Assert.IsTrue(world.Session.QueryLife(life).View!.Status is { IsUnconscious: true, IsDead: false });
        Assert.AreEqual((Neutral, false), world.Talk());
    });
}
