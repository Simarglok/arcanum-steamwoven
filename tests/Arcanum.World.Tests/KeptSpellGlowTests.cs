using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The glow of a kept spell that began before what a critter does now stands in a lower slot of the goal table. In Steamwoven it hides nothing from the town route, a press on an attacker, the
/// hero's blow back and the end of combat mode; Original reads the first run only (<see cref="CombatAnomalyProfile.OverlayHidesRun"/>, ledger R6709).
/// </summary>
[TestClass]
public sealed class KeptSpellGlowTests
{
    private const string Hero = AreaHeroRunsHost.Hero;
    private const int Entry = 309; // the loop of Entangle; any entry that plays until its spell ends does

    // What the viewer and the quest kit do for a spell's eye candy that plays until the spell ends.
    private static void Glow(GameSessionOwner session, string critter)
    {
        var effects = new AreaEyeCandyHost(session, i => i == Entry ? new(0x1000, SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0) : null,
            (_, _) => new(10, 7, 50, 0, true, true));
        Assert.IsTrue(effects.Play(critter, Entry, 0, 0));
    }

    private static void Starts(GameSessionOwner session, string critter, GoalFrame goal) =>
        Assert.IsTrue(session.StartGoal(new(critter, GoalStarters.Generic, goal), new Ports()).Started);

    private static void TheGlowIsFirst(GameSessionOwner session, string critter) =>
        Assert.AreEqual(GoalType.EyeCandy, session.QueryGoals().FirstRunOf(critter)!.Bottom.Goal, "setup: the glow stands in the lower slot");

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void ATownRouteOfThreeWaypointsUnderAGlow(RuleMode rules)
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        session.SelectRules(rules);
        Glow(session, Hero);
        var host = new AreaHeroRunsHost(session, new AreaHeroRunsHostTests.Feet());
        Assert.AreEqual(HeroWalkRunResult.Started, host.Walk(new CellCoord(103, 100), run: false));
        TheGlowIsFirst(session, Hero);

        var second = host.AppendWalk(new CellCoord(103, 103));
        var third = host.AppendWalk(new CellCoord(106, 103));

        var appended = rules == RuleMode.Steamwoven ? HeroWalkAppendResult.Appended : HeroWalkAppendResult.NoRun;
        Assert.AreEqual((appended, appended), (second, third));
        Assert.AreEqual(rules == RuleMode.Steamwoven ? 3 : 1, host.WalkRun!.Depth, "the waypoints the walk holds");
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void APressOnAGlowingAttackerEntersCombatMode(RuleMode rules, bool enters)
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(rules);
        bool Press() => AreaHeroAttackerClick.EntersCombatMode(f.Session, heroActing: true, f.A, targetDead: false, alt: false, shift: false);
        Glow(f.Session, f.A);
        Assert.IsFalse(Press(), "a glow alone is no attack");
        Starts(f.Session, f.A, new GoalFrame(GoalType.Attack, Hero));
        TheGlowIsFirst(f.Session, f.A);

        Assert.AreEqual(enters, Press());
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, GoalType.Fidget, true)]
    [DataRow(RuleMode.Original, GoalType.Fidget, false)]
    [DataRow(RuleMode.Steamwoven, GoalType.MoveToTile, false)]
    public void AGlowingHeroStrikesBackWhenItIsIdle(RuleMode rules, GoalType does, bool strikes)
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(rules);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { HeroAutoAttack = () => true });
        host.DrainNotices();
        Glow(f.Session, Hero);
        Starts(f.Session, Hero, new GoalFrame(does));
        TheGlowIsFirst(f.Session, Hero);

        host.SpellAttacked(f.A, Hero);

        Assert.AreEqual(strikes, host.DrainNotices().Any(n => n.Kind == AreaAiNoticeKind.HeroAttacksBack && n.Npc == f.A));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void TheHeldFidgetOfAGlowingNpcEndsWithItsCombatMode(RuleMode rules, bool ends)
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(rules);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { AnimationClip = (_, animation) => animation == 0 ? new(3, 10) : null });
        host.Frame(0);
        Glow(f.Session, f.A);
        host.EnterCombatMode(f.A);
        Assert.AreEqual(GoalType.Fidget, f.Session.QueryGoals().MainRunOf(f.A)?.Bottom.Goal, "setup: the entry's fidget");
        TheGlowIsFirst(f.Session, f.A);

        host.LeaveCombatMode(f.A);

        Assert.AreEqual(ends, f.Session.QueryGoals().MainRunOf(f.A) is null);
        TheGlowIsFirst(f.Session, f.A);
    }

    private sealed class Ports : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }
}
