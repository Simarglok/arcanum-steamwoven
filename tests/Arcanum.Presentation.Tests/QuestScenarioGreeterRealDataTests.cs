using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// The hero's click on a guard at the entrance of the Dernholm palace (map 1, prototype 17098, a heartbeat script and no dialog script): the talk goal walks to him and he greets, with no window.
/// Opt-in: <c>DAT_ROOT</c>; without it inconclusive.
/// </summary>
[TestClass]
public sealed class QuestScenarioGreeterRealDataTests
{
    private static readonly CellCoord Entrance = new(79072, 105620);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_palace_guard_is_walked_up_to_and_greets_without_a_window(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", Entrance);
        world.Session.SelectRules(mode);
        world.StartAi();
        world.Frames(10);
        static int Reach(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        var row = world.Area.Snapshot.Objects.Where(o => o.PrototypeNumber == 17098 && AreaGreeters.IsGreeter(o))
            .OrderBy(o => Reach(new((int)o.WorldX!, (int)o.WorldY!), Entrance)).First();
        var guard = world.Talk.Greeters.Of(row.Key) ?? throw new AssertFailedException("the click finds no talk target");
        var entity = AreaConversationState.EntityId(row);
        var at = world.CellOf(entity)!.Value;
        CellCoord? stood = null;
        foreach (var (dx, dy) in new[] { (0, 8), (0, 10), (8, 0), (-8, 0), (0, -8), (6, 6), (-6, 6) })
            if (world.Actions.Place(new(at.X + dx, at.Y + dy))) { stood = world.HeroCell; break; }
        Assert.IsNotNull(stood, "a cell to click from");
        world.Frames(5);
        var shown = world.Log.Events.Count;

        var click = world.Actions.Requests.Apply(new ObjectClickRequest(entity));

        Assert.AreEqual((HeroRequestOutcome.Done, Arcanum.Simulation.Goals.HeroClickGoal.Talk), (click.Outcome, click.Click));
        Assert.IsTrue(world.WaitUntil(() => world.Log.Events.Skip(shown).Any(e => e.Event.Kind is "dialog-open" or "dialog-none")), "the talk was answered");
        world.Frames(1);
        var events = string.Join("; ", world.Log.Events.Skip(shown).Select(e => e.Event.ToString()));
        Assert.IsTrue(world.Log.Events.Skip(shown).Any(e => e.Event.Kind == "dialog-none" && e.Event.Detail == nameof(AreaConversationStartStatus.GenericGreeting)), events);
        Assert.IsNull(world.Dialog.Open, "no window opened");
        Assert.IsTrue(Reach(world.HeroCell, world.CellOf(entity)!.Value) < Reach(stood!.Value, at), "the hero walked up");
        Assert.IsFalse(string.IsNullOrWhiteSpace(world.Talk.Begin(guard, greetingRefused: _ => false).GreetingLine), "the installed texts give a line");

        // Beside him the click is a walk and nobody speaks.
        world.Talk.Scripts.TakeFloats();
        shown = world.Log.Events.Count;
        var beside = new[] { (2, 0), (-2, 0), (0, 2), (0, -2), (2, 2), (-2, -2) }.Select(d => new CellCoord(at.X + d.Item1, at.Y + d.Item2)).Where(cell => cell != world.HeroCell);
        Assert.IsTrue(beside.Any(cell => world.WalkTo(cell, 200)), "the hero walks to a tile beside the guard");
        Assert.IsFalse(world.Log.Events.Skip(shown).Any(e => e.Event.Kind.StartsWith("dialog-", StringComparison.Ordinal)), "no talk");

        // His body is no talk target.
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Critter(entity, new Arcanum.Simulation.Combat.LifeFacts(), Arcanum.Simulation.Combat.LifeState.Unharmed)).Disposition);
        Assert.AreNotEqual(Arcanum.Simulation.Goals.HeroClickGoal.Talk, world.Actions.Requests.Apply(new ObjectClickRequest(entity)).Click);
    }
}
