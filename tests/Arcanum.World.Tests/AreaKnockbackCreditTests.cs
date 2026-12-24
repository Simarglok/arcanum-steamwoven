using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5394 (0x434E80, 0x42FA50, 0x4B4390, 0x45DA20): the collision damage of a knockback credits the push's source: the hero's bump gives the damage experience and the kill award, a follower's only the kill award to its
/// leader, a stranger's nothing (but it is the killer); the bump never stuns or knocks down. Invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaKnockbackCreditTests
{
    private const string Follower = "oid:mid", Hero = SessionSpellCaster.Hero;
    private const int Worth = 500, Pool = 400, Deadly = 100_000;

    private sealed class Fixture : IDisposable
    {
        public readonly List<(string Victim, string? Attacker)> Asked = [];
        public readonly List<string?> Killers = [];
        public bool Dies = true;
        public AreaAiRouteTests.Scene Scene { get; }
        public GameSessionOwner Session => Scene.Session;

        public Fixture()
        {
            var row = AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20));
            static AreaFieldValue[] Paid(IEnumerable<AreaFieldValue> fields) => [.. fields.Select(f => f.Slot == 74 ? f with { Number = Worth } : f.Slot == 75 ? f with { Number = Pool } : f)];
            row = row with { DirectFields = Paid(row.DirectFields), EffectiveFields = Paid(row.EffectiveFields) };
            var levels = ExperienceTable.Create(Enumerable.Range(1, 51).Select(level => 100_000 * (level - 1)).ToArray());
            Scene = AreaAiRouteTests.Open(row, takingDamage: (victim, attacker) => { Asked.Add((victim, attacker)); return true; },
                experience: SessionExperienceRules.Create(levels, new Dictionary<int, int>(), new Dictionary<int, int>())!);
            Session.DyingScript = request => { Killers.Add(request.Killer); return Dies; };
            Assert.AreEqual(GameSessionDisposition.Changed, Session.ForceJoinParty(Session.Version, Follower).Disposition);
        }

        public int Experience => Session.QueryHeroExperience()!.Experience;
        public SessionCombatant? Focus => Session.QueryDanger(Scene.Npc).Focus;
        public LifeState State => Session.QueryLifeRecord(Scene.Npc)!.Value.State;
        public void Dispose() => Session.Dispose();
    }

    [TestMethod]
    public void AHeroBumpThatDoesNotKillGivesTheDamageExperienceOnly()
    {
        using var f = new Fixture();
        var maximum = f.Session.QueryLife(f.Scene.Combat!.Build(f.Session, f.Scene.Npc).Combat!.Target).View!.Status.MaxHitPoints;
        f.Scene.Host.PushBump(f.Scene.Npc, maximum / 2, Hero);
        Assert.IsTrue(f.State.HitPointDamage is >= 1 && f.State.HitPointDamage <= maximum / 2);
        Assert.AreEqual(Worth * (f.State.HitPointDamage * 100 / maximum) / 100, f.Experience, $"the share of the worth for the {f.State.HitPointDamage} of {maximum} hit points taken");
        Assert.IsTrue(f.Experience > 0, $"the seed's roll reaches a whole percent: {f.State.HitPointDamage} of {maximum}");
        var record = f.Session.QueryNpcExperience(f.Scene.Npc)!.Value;
        Assert.AreEqual((Worth, Pool - f.Experience), (record.Worth, record.Pool), "the share left the pool, the worth is the kill's");
        Assert.AreEqual((f.Scene.Npc, (string?)null), f.Asked.Single(), "the credit object is no attacker for the taking-damage script");
        Assert.AreEqual(0, f.Killers.Count);
        Assert.IsNull(f.Focus, "a living victim gets no focus on the credit object");
    }

    [TestMethod]
    [DataRow(Hero, Pool + 100)]
    [DataRow(Follower, 100)]
    [DataRow("oid:stranger", 0)]
    [DataRow(null, 0)]
    public void ADeadlyBumpNamesItsSourceAsTheKillerAndPaysTheHeroForItsOwnAndItsFollowersKill(string? credit, int expected)
    {
        using var f = new Fixture();
        f.Scene.Host.PushBump(f.Scene.Npc, Deadly, credit);
        Assert.IsTrue(f.Session.QueryNpcKilled(f.Scene.Npc));
        Assert.AreEqual(credit, f.Killers.Single(), "the dying script's triggerer is the credit object itself");
        Assert.AreEqual(credit is null ? null : credit == Hero ? SessionCombatant.Hero : SessionCombatant.Critter(credit), f.Focus, "the killer field (0x11B)");
        Assert.AreEqual(expected, f.Experience, "the pool for the damage goes to a hero credit only, 20 % of the worth also for its follower's kill");
        Assert.AreEqual(credit is null ? null : 0, f.Session.QueryNpcExperience(f.Scene.Npc)?.Pool, "any credit object empties the pool");
        Assert.AreEqual((f.Scene.Npc, (string?)null), f.Asked.Single());
    }

    [TestMethod]
    public void ADeathTheDyingScriptStopsPaysTheDamageExperienceAndNoKillAward()
    {
        using var f = new Fixture { Dies = false };
        f.Scene.Host.PushBump(f.Scene.Npc, Deadly, Hero);
        Assert.AreEqual(Hero, f.Killers.Single());
        Assert.AreEqual(Pool, f.Experience);
        Assert.IsNull(f.Focus);
    }

    [TestMethod]
    public void ABumpStartsNoStunAndNoKnockDown()
    {
        for (var maximum = 1; maximum <= 32; maximum++)
        {
            using var f = new Fixture();
            f.Scene.Host.PushBump(f.Scene.Npc, maximum, Hero);
            Assert.IsFalse(f.State.Conditions.HasFlag(LifeConditions.Stunned), $"maximum {maximum}");
            var status = f.Scene.Combat!.Build(f.Session, f.Scene.Npc).Combat!;
            var life = f.Session.QueryLife(status.Target).View!.Status;
            if (life.IsDead || life.IsUnconscious) continue;
            Assert.IsFalse(f.Session.QueryGoals().RunsOf(f.Scene.Npc).Any(r => r.Bottom.Goal is GoalType.KnockDown or GoalType.AnimateStunned), $"maximum {maximum}: a conscious NPC neither falls nor is stunned");
        }
    }

    [TestMethod]
    [DataRow(Hero)]
    [DataRow(null)]
    public void ThePushKeepsItsSourceUntilTheCollision(string? credit)
    {
        using var f = new Fixture();
        // The hero stands at (14, 20): the NPC pushed east from the west meets it on the way.
        KnockbackFinished? ended = null;
        var host = new AreaKnockbackHost(f.Session, new AreaAiKnockbackBodies(() => f.Scene.Host), (_, end) => ended = end);
        var step = new FrameStep(f.Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, () => host) };
        Assert.IsTrue(host.Start(f.Scene.Npc, new CellCoord(8, 20), credit));
        Assert.AreEqual(credit, host.Active.Single().Source);
        for (var t = 0; t < 2000; t += 20) step.AdvanceHost(20);
        Assert.AreEqual(KnockbackOutcome.Blocked, ended!.Outcome);
        Assert.IsTrue(f.State.HitPointDamage > 0);
        Assert.AreEqual(credit is not null, f.Experience > 0);
    }
}
