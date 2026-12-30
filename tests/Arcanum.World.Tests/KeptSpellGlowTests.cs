using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The glow of a kept spell that began before what a critter does now stands in a lower slot of the goal table. In Steamwoven it hides nothing from the town route, a click on the ground during it,
/// a new destination for an NPC's walk, a press on an attacker, the hero's blow back and the end of combat mode; Original reads the first run only (<see cref="CombatAnomalyProfile.OverlayHidesRun"/>, ledger R6709).
/// </summary>
[TestClass]
public sealed class KeptSpellGlowTests
{
    private const string Hero = AreaHeroRunsHost.Hero;
    private const int Entry = 309; // the loop of Entangle; any entry that plays until its spell ends does

    // What the viewer and the quest kit do for a spell's eye candy that plays until the spell ends.
    internal static AreaEyeCandyHost Glow(GameSessionOwner session, string critter)
    {
        var effects = new AreaEyeCandyHost(session, i => i == Entry ? new(0x1000, SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0) : null,
            (_, _) => new(10, 7, 50, 0, true, true));
        Assert.IsTrue(effects.Play(critter, Entry, 0, 0));
        return effects;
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
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    public void AClickDuringATownRouteUnderAGlow(RuleMode rules, bool run)
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        session.SelectRules(rules);
        Glow(session, Hero);
        var host = new AreaHeroRunsHost(session, new AreaHeroRunsHostTests.Feet());
        CellCoord first = new(103, 100), clicked = new(108, 104);
        Assert.AreEqual(HeroWalkRunResult.Started, host.Walk(first, run: false));
        // The route's other waypoint, put there as AppendWalk does where no glow hides the walk.
        Assert.IsTrue(session.InsertGoalAtBottom(host.WalkRun!.Handle, new GoalFrame(GoalType.MoveToTile, tile: new CellCoord(103, 103))).Inserted);
        Assert.IsTrue(host.MarkTravelFollow());
        TheGlowIsFirst(session, Hero);
        var route = host.WalkRun!.Handle;

        var click = host.Walk(clicked, run);

        var kept = rules == RuleMode.Steamwoven;
        Assert.AreEqual(kept ? HeroWalkRunResult.Retargeted : HeroWalkRunResult.Started, click);
        Assert.AreEqual((kept, kept), (host.WalkRun!.Handle == route, host.TravelFollowing), "the route's run and its follow flag");
        CollectionAssert.AreEqual(kept ? new CellCoord?[] { clicked, first } : [clicked], host.WalkRun.Frames.Select(f => f.Tile).ToArray(), "the last waypoint, the bottom goal, is the click's");
        TheGlowIsFirst(session, Hero);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, "already walking there", "retargeted")]
    [DataRow(RuleMode.Original, "started", "started")]
    public void ANewDestinationForTheWalkOfAGlowingNpc(RuleMode rules, string same, string other)
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(rules);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        Glow(f.Session, f.A);
        CellCoord goal = new(50, 10), next = new(50, 12);
        Assert.AreEqual("started", host.OrderWalk(f.A, goal));
        TheGlowIsFirst(f.Session, f.A);

        Assert.AreEqual((same, other), (host.OrderWalk(f.A, goal), host.OrderWalk(f.A, next)), "the routine's walk");
        Assert.AreEqual((same, other), (host.ScriptWalk(f.A, next, run: false), host.ScriptWalk(f.A, goal, run: false)), "a script's walk");
        Assert.AreEqual(goal, host.RunOf(f.A)!.Bottom.Tile);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void AScriptsRunOfAGlowingNpcRuns(RuleMode rules)
    {
        var f = AreaAiHostRebindTests.Open();
        using var _ = f;
        f.Session.SelectRules(rules);
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]));
        Glow(f.Session, f.A);

        Assert.AreEqual("started", host.ScriptWalk(f.A, new(50, 10), run: true));

        TheGlowIsFirst(f.Session, f.A);
        Assert.IsTrue((host.RunOf(f.A)!.Flags & GoalRunFlags.Running) != 0);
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
