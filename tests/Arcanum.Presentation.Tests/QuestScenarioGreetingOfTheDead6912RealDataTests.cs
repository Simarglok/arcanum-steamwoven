using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): who says the line of the dead (NPC lines 1500 to 1599). A townsman killed and raised greets as before; the bodies that lie in the mines from the start say it when they are
/// asked, until they are raised. Only line numbers are compared, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioGreetingOfTheDead6912RealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void A_townsman_killed_and_raised_greets_as_a_living_one()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", new CellCoord(90226, 84176));
        world.StartAi();
        var people = world.Talk.Speakers.Where(speaker => Line(world.Talk.Begin(speaker)) is { Kind: DialogLineOriginKind.Generated }).ToArray();
        Console.WriteLine("6912: greet with g: " + string.Join(", ", people.Select(speaker => speaker.ScriptId)));
        Assert.IsTrue(people.Length > 0, "a greeting in the shown window");
        foreach (var speaker in people)
        {
            var life = Life(world, speaker);
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, life).Disposition);
            Assert.AreEqual(world.Talk.DeathSpeech(speaker) == true ? AreaConversationStartStatus.Started : AreaConversationStartStatus.GenericGreeting, world.Talk.Begin(speaker).Status);
            Assert.IsTrue(world.Session.Heal(world.Session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Outcome!.Events.HasFlag(LifeEvents.Resurrected));
            var line = Line(world.Talk.Begin(speaker));
            Assert.IsNotNull(line, $"{speaker.ScriptId} talks again");
            Assert.IsFalse(OfTheDead(line), $"{speaker.ScriptId} raised: {line}");
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void The_bodies_of_the_mines_say_the_line_of_the_dead_until_they_are_raised()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, "bmc", QuestWorld.MapStart(root, "bmc"));
        world.StartRound(); world.StartAi();
        var bodies = world.Ai.Scene.Npcs.Where(npc => world.Session.QueryNpcDead(npc.Entity))
            .Select(npc => world.Talk.Speakers.FirstOrDefault(speaker => speaker.Row.Key == npc.Row.Key) ?? world.Talk.Greeters.Of(npc.Row)).OfType<AreaSpeaker>().ToArray();
        Console.WriteLine($"6912: bodies that can be asked {bodies.Length}");
        Assert.AreEqual(8, bodies.Length);
        foreach (var body in bodies)
        {
            Assert.IsNull(world.Session.QueryLifeRecord(AreaEntity(body)), "no death time");
            var dead = world.Talk.Begin(body);
            Assert.AreEqual(AreaConversationStartStatus.GenericGreeting, dead.Status, dead.Detail);
            StringAssert.Matches(dead.Detail, new("Generated 15[0-9][0-9]\\)$"));
            Assert.IsTrue(world.Session.Heal(world.Session.Version, Life(world, body), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Outcome!.Events.HasFlag(LifeEvents.Resurrected));
            var raised = world.Talk.Begin(body);
            Assert.IsFalse(System.Text.RegularExpressions.Regex.IsMatch(raised.Detail, "Generated 15[0-9][0-9]\\)$"), raised.Detail);
        }
    }

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static string AreaEntity(AreaSpeaker speaker) => AreaConversationState.EntityId(speaker.Row);

    private static DialogLineOrigin? Line(AreaConversationStart start) => start.Conversation?.NpcLine?.Origin;

    private static bool OfTheDead(DialogLineOrigin line) => line is { Kind: DialogLineOriginKind.Generated, Number: >= 1500 and <= 1599 };

    private static SessionLifeTarget Life(QuestWorld world, AreaSpeaker speaker) =>
        world.Combat.Build(world.Session, world.Area.Snapshot.RuntimeMap, AreaEntity(speaker)).Combat!.Target;
}
