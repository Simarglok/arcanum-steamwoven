using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Stand = Arcanum.World.Tests.HeroRangeStepTests.Stand;

namespace Arcanum.World.Tests;

/// <summary>
/// An effect playing on the hero (an overlay run, 0x423300) is no action of the hero: the requests over the real adapter, runs host and goal table, with a looping eye candy as the hero's only run.
/// </summary>
[TestClass]
public sealed class HeroOverlayRunClickTests
{
    private const int Entry = 309; // the loop of Entangle; any entry that plays forever does

    private sealed class Scene : IDisposable
    {
        private readonly AreaHeroRunsHost _runs;
        public GameSessionOwner Session { get; } = ConversationSessionFixture.CreateWithHero();
        public HeroRequestHost Requests { get; }
        public HeroAdapter Adapter { get; }
        public GoalHandle Effect { get; }
        public HeroClickFacts Click = new(true, false, false, false, true, HeroClickTarget.Critter);
        public GoalRunTable Goals => Session.QueryGoals();
        public GoalRun? Main => Goals.MainRunOf(AreaHeroRunsHost.Hero);

        public Scene(bool round, uint play = 0)
        {
            AreaHeroRunsHost? runs = null;
            var ports = Stand.Of<IHeroPorts>();
            Adapter = new HeroAdapter(Stand.Of<IHeroLive>(("get_Session", () => Session), ("get_Runs", () => runs), ("get_Ports", () => ports), ("get_Acting", () => true), ("get_AreaMode", () => true),
                ("ClickFacts", () => Click)));
            runs = _runs = new AreaHeroRunsHost(Session, Adapter);
            Requests = new HeroRequestHost(Adapter);
            if (round)
            {
                var world = new AreaCombatWorld(1, () => [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null)], _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });
                Assert.AreEqual(GameSessionDisposition.Changed, Session.StartCombatRound(Session.Version, world).Disposition);
                Assert.IsTrue(Session.QueryCombatRound()!.Actor.IsHero);
            }
            var effects = new AreaEyeCandyHost(Session, i => i == Entry ? new(0x1000, SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Foreground | SpellEyeCandyFlags.Forever, -1, null, (0, 0, 0), 0) : null,
                (_, _) => new(10, 7, 50, 0, true, true));
            Assert.IsTrue(effects.Play(AreaHeroRunsHost.Hero, Entry, play, 0));
            Effect = Goals.RunsOf(AreaHeroRunsHost.Hero).Single().Handle;
        }

        public bool EffectPlays => Goals.TryGet(Effect, out var run) && !run.Done;
        public void Dispose() => Session.Dispose();
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnAttackAUseAndAPickupStartWhileOnlyAnEffectPlaysOnTheHero(bool round)
    {
        foreach (var (kind, click, goal) in new[]
        {
            (HeroClickTarget.Critter, HeroClickGoal.Attack, GoalType.Attack), (HeroClickTarget.Scenery, HeroClickGoal.UseObject, GoalType.UseObject),
            (HeroClickTarget.Container, HeroClickGoal.UseContainer, GoalType.UseContainer), (HeroClickTarget.Item, HeroClickGoal.Pickup, GoalType.PickupItem),
        })
        {
            using var scene = new Scene(round);
            scene.Click = scene.Click with { Kind = kind };
            var result = scene.Requests.Apply(new ObjectClickRequest("obj:1"));
            Assert.AreEqual((HeroRequestOutcome.Done, click, HeroClickStart.Start), (result.Outcome, result.Click, result.Start!.Value), kind.ToString());
            Assert.AreEqual(goal, scene.Main!.Bottom.Goal);
            Assert.IsTrue(scene.EffectPlays, "the effect plays on beside it");
            // The action itself is a main run: the next click of the round adds nothing to it.
            if (round) Assert.AreEqual(HeroClickStart.FlagsOnly, scene.Requests.Apply(new ObjectClickRequest("obj:2")).Start, kind.ToString());
        }
    }

    // The hero's own spell leaves its effect on the hero with a callback into the cast; every kind of eye candy is an overlay.
    [TestMethod]
    [DataRow(0u, GoalType.EyeCandy)]
    [DataRow(AiExecutorRules.PlayReverse, GoalType.EyeCandyReverse)]
    [DataRow(AiExecutorRules.PlayCallback, GoalType.EyeCandyCallback)]
    [DataRow(AiExecutorRules.PlayEndCallback, GoalType.EyeCandyEndCallback)]
    [DataRow(AiExecutorRules.PlayFireDamage, GoalType.EyeCandyFireDamage)]
    public void TheEffectOfTheHerosOwnSpellHoldsNoClickOfTheRound(uint play, GoalType effect)
    {
        using var scene = new Scene(round: true, play);
        Assert.IsTrue(scene.Goals.TryGet(scene.Effect, out var run));
        Assert.AreEqual(effect, run.Bottom.Goal);
        Assert.AreEqual(HeroRequestOutcome.Done, scene.Requests.Apply(new ObjectClickRequest("obj:1")).Outcome);
        Assert.AreEqual(GoalType.Attack, scene.Main!.Bottom.Goal);
    }

    [TestMethod]
    public void AThrowAndAnItemUseStartInARoundWhileOnlyAnEffectPlaysOnTheHero()
    {
        foreach (var (request, goal) in new (HeroRequest, GoalType)[]
        {
            (new ThrowRequest("kit:7", new(60, 12), null), GoalType.ThrowItem), (new UseItemRequest("kit:7", "obj:1", false, false), GoalType.UseItem), (new UseItemOnTileRequest("kit:7", new(60, 12)), GoalType.UseItemOnTile),
        })
        {
            using var scene = new Scene(round: true);
            Assert.AreEqual(HeroRequestOutcome.Done, scene.Requests.Apply(request).Outcome, goal.ToString());
            Assert.AreEqual(goal, scene.Main!.Bottom.Goal);
            Assert.IsTrue(scene.EffectPlays);
        }
    }

    // 0x424070 through 0x44E2C0: the level-3 interrupt passes over a run whose current goal has the no-interrupt flag, whatever its priority (5 for an eye candy), and ends the runs beside it.
    [TestMethod]
    public void AnEffectRefusesNoInterruptAndIsNoActionOfTheHero()
    {
        using var scene = new Scene(round: true);
        var facts = scene.Adapter.Facts();
        Assert.AreEqual((0, false), (facts.HighestRunPriority, facts.HasMainRun));
        Assert.AreNotEqual(HeroRequestOutcome.Refused, scene.Requests.Apply(new StopRequest(null)).Outcome);
        Assert.AreEqual(HeroRequestOutcome.Unchanged, scene.Requests.Apply(new ReleaseWalkRequest()).Outcome);
        scene.Requests.Apply(new ObjectClickRequest("obj:1"));
        facts = scene.Adapter.Facts();
        Assert.AreEqual((3, true), (facts.HighestRunPriority, facts.HasMainRun));
        Assert.AreEqual(HeroRequestOutcome.Done, scene.Requests.Apply(new StopRequest(null)).Outcome, "the right release ends the attack beside the effect");
        Assert.IsNull(scene.Main);
        Assert.IsTrue(scene.EffectPlays);
    }
}
