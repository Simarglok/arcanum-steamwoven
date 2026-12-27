using Arcanum.Presentation;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The skill clip of the hero's body (goal 86 after a failed theft, ledger R5753-2) and everything that cuts it.</summary>
[TestClass]
public sealed class HeroSkillClipTests
{
    private readonly object _game = new();
    private readonly HeroSkillClip _clip = new();

    private static GoalRun Run(int id = 1) => new("pc", new GoalHandle(0, id), new GoalFrame(GoalType.AttemptPickpocket, "pp:npc:1") { Item = "item:1", Skill = 5 });

    private static DiagnosticGridActor Actor(GridWireFixture fixture, bool skill = true)
    {
        var body = skill ? AreaHeroKnockdownTests.LoadWoman(("art/critter/HMF/HMFUWXAm.art", AreaHeroKnockdownTests.Art(9, 7, actionFrame: 8))) : AreaHeroKnockdownTests.LoadWoman();
        var actor = new DiagnosticGridActor();
        actor.Configure(fixture.Snapshot, SimulationTime.At(0), StepDuration.Of(8));
        actor.UseProfile(body.Profile, body.Timing);
        return actor;
    }

    private int Begin(DiagnosticGridActor actor, bool? success = false, GoalRun? asks = null, object? game = null, long now = 0)
    {
        _clip.AttemptMade(_game, Run(), success);
        return _clip.Begin(game ?? _game, asks ?? Run(), actor, now);
    }

    [TestMethod]
    public void AFailedTheftPlaysTheWholeClipInTheFacingOfTheAttempt()
    {
        using var fixture = new GridWireFixture();
        var actor = Actor(fixture);
        var facing = actor.StandingFacing;
        Assert.AreEqual(1278, Begin(actor, now: 5000));
        Assert.IsTrue(_clip.Playing);
        Assert.IsTrue(_clip.Follow(actor, _game, Run(), true, 5000));
        Assert.AreEqual((ActorDiagnosticAction.Skill, facing, 1), (actor.State.Action, actor.State.Facing, actor.CurrentFrame));
        Assert.IsFalse(_clip.Follow(actor, _game, Run(), true, 5141), "the same frame draws nothing anew");
        Assert.IsTrue(_clip.Follow(actor, _game, Run(), true, 6277));
        Assert.AreEqual(8, actor.CurrentFrame);
        Assert.IsTrue(_clip.Follow(actor, _game, null, true, 6278), "the run popped");
        Assert.AreEqual((ActorDiagnosticAction.Idle, facing, false), (actor.State.Action, actor.State.Facing, _clip.Playing));
    }

    [TestMethod]
    public void AWonOrRefusedTheftAndABodyWithoutTheArtPlayNothing()
    {
        using var fixture = new GridWireFixture();
        var actor = Actor(fixture);
        Assert.AreEqual(0, Begin(actor, success: true));
        Assert.AreEqual(0, Begin(actor, success: null));
        Assert.AreEqual(0, _clip.Begin(_game, Run(), actor, 0), "no attempt at all (a run a load restored after it)");
        Assert.AreEqual(0, Begin(Actor(fixture, skill: false)), "a missing ART does not hold the run");
        Assert.IsFalse(_clip.Playing);
        Assert.IsFalse(_clip.Follow(actor, _game, Run(), true, 100));
        Assert.IsNull(actor.AttackPose);
    }

    [TestMethod]
    public void AFailureIsPlayedOnceAndOnlyByTheRunThatAsked()
    {
        using var fixture = new GridWireFixture();
        var actor = Actor(fixture);
        Assert.AreEqual(1278, Begin(actor));
        Assert.AreEqual(0, _clip.Begin(_game, Run(), actor, 10), "once");
        Assert.AreEqual(0, Begin(actor, asks: Run(2)), "another run");
        Assert.AreEqual(0, Begin(actor, game: new object()), "a loaded game with an equal run");
        _clip.AttemptMade(_game, null, false);
        Assert.AreEqual(0, _clip.Begin(_game, Run(), actor, 0), "the attempt's own consequences ended the run");
    }

    [TestMethod]
    public void ANewOrderAHitThatFellsTheHeroAMapChangeAndALoadCutTheClip()
    {
        using var fixture = new GridWireFixture();
        var actor = Actor(fixture);
        void Cut(string why, Func<bool> frame)
        {
            Begin(actor);
            Assert.IsTrue(_clip.Follow(actor, _game, Run(), true, 200), why);
            Assert.IsTrue(frame(), why);
            Assert.AreEqual((null, false), (actor.AttackPose, _clip.Playing), why);
            Assert.IsFalse(_clip.Follow(actor, _game, Run(), true, 300), why + ": it does not come back");
        }
        Cut("a new order replaced the run", () => _clip.Follow(actor, _game, Run(2), true, 250));
        Cut("a map change or a round's start ended the run", () => _clip.Follow(actor, _game, null, true, 250));
        Cut("the hero cannot act", () => _clip.Follow(actor, _game, Run(), false, 250));
        Cut("a loaded game with an equal run", () => _clip.Follow(actor, new object(), Run(), true, 250));
        Cut("the scene closed", () => { _clip.Stop(actor); return true; });
        Cut("no game", () => _clip.Follow(actor, null, Run(), true, 250));
    }

    [TestMethod]
    public void AnAttackThatReplacedTheRunKeepsItsOwnPose()
    {
        using var fixture = new GridWireFixture();
        var actor = Actor(fixture);
        Begin(actor);
        _clip.Follow(actor, _game, Run(), true, 0);
        actor.AttackPose = (ActorDiagnosticAction.Attack, 2, 0);
        Assert.IsFalse(_clip.Follow(actor, _game, null, true, 50));
        Assert.AreEqual((ActorDiagnosticAction.Attack, 2, 0), actor.AttackPose);
    }
}
