using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the three story NPCs who have words of their own after a raise (docs/research/ledger/ARC-SCRIPT-6926.md): Professor James, Charles Brehgo and Virgil in the cellar of Caladon,
/// where Elder Joachim then comes. Each dies as the story has it and is raised by the hero's own cast. Script, line and reply numbers only, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioRaisedStoryNpcsRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private const int James = 2284, Bandit = 2652, Brehgo = 2789, Virgil = 1324, VirgilRaised = 1712, Joachim = 1912, Cellar = 24;

    [TestMethod, TestCategory("RealData")]
    public void Professor_james_thanks_warns_and_runs_off()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, new CellCoord(45521, 65385), premade: "human-male");
        world.UseResidency(); // a body of the map ticks since the load of its sector
        world.MakeCaster(); world.StartRound(); world.StartAi();
        // The bandit beside him speaks to the hero first; that talk is not this scenario's.
        Assert.IsTrue(world.WaitUntil(() => world.Dialog.ConversationOpen, 40));
        Assert.AreEqual(Bandit, Now(world).Item1);
        world.EndTalk();
        foreach (var bandit in world.Talk.Speakers.Where(speaker => speaker.ScriptId == Bandit).Select(speaker => AreaConversationState.EntityId(speaker.Row)).ToArray())
            if (!world.Session.QueryNpcDead(bandit)) Assert.IsTrue(world.Slay(bandit, null));
        world.EndFight();
        var james = world.EntityOf(James);
        Assert.IsTrue(world.Session.QueryNpcDead(james), "the map's data holds him dead");
        Assert.IsNull(world.Raise(james));
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, James, 1), world.Ask(james));
        Replies(world, 3, 111, 12, 31);
        world.Frames(1);
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, James, 80), world.Ask(james), "the second talk, on his way");
        Replies(world, 81);
        // The hero stays behind: a tick more than 30 tiles from him ends the run (0x4AD200), a few cells short of the goal (45486, 65388); on which one is up to the rolls.
        world.Frames(400);
        Assert.IsTrue(world.CellOf(james) is { X: >= 45486 and <= 45490, Y: >= 65385 and <= 65388 }, $"he runs off: {world.CellOf(james)}");
        Assert.IsFalse(world.IsOff(james), "no heartbeat runs so far from the hero");
        Assert.IsTrue(world.Actions.Place(new(45488, 65385)));
        Assert.IsTrue(world.WaitUntil(() => world.IsOff(james), 200), "his heartbeat (2285) switches him off, without a load");
    }

    [TestMethod, TestCategory("RealData")]
    public void Brehgo_says_his_line_at_each_raise_and_the_attack_of_his_script_is_lost_because_he_is_dead()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, "crash site cave", new CellCoord(2070, 2001), premade: "human-male");
        world.UseResidency();
        world.MakeCaster(); world.StartRound(); world.StartAi();
        world.NpcsAct = false; // the beasts of the cave
        world.Frames(5);
        world.EndFight();
        var brehgo = world.EntityOf(Brehgo);
        Assert.IsNull(world.CallSpirit(brehgo));
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, Brehgo, 2), world.Ask(brehgo), "his spirit");
        world.EndTalk();
        for (var raise = 1; raise <= 2; raise++)
        {
            Assert.IsTrue(world.Session.QueryNpcDead(brehgo));
            Assert.IsNull(world.Raise(brehgo), $"raise {raise}");
            Assert.AreEqual(raise, Said(world, $"{Brehgo}:245"), "the line of the raise script, said by the one still dead");
            Assert.AreEqual(DangerState.None, world.Session.QueryDanger(brehgo).State, "the original refuses the attack of a dead one (0x4A9650), so he stands up in peace");
            world.NpcsAct = true; world.Frames(100); world.NpcsAct = false;
            Assert.AreEqual(DangerState.None, world.Session.QueryDanger(brehgo).State, "his own passes begin no fight either");
            Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, Brehgo, 2), world.Ask(brehgo), "alive he says what his spirit says");
            Assert.IsTrue(world.Slay(brehgo, null));
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void Virgil_leaves_dies_in_the_cellar_and_comes_back_changed_and_joachim_comes()
    {
        if (Root() is not { } root) return;
        var town = QuestWorld.Open(root, Main, new CellCoord(96391, 18912), premade: "human-male");
        var virgil = town.AddCompanion(Virgil);
        town.RaiseStory(15);
        town.StartRound(); town.StartAi(); town.Frames(5);
        // The step onto the first tile (script 2498) begins his farewell (2019); he walks to the second (2023), which sends him to the cellar.
        town.Ai.PlaceTeleported(virgil, new(96391, 18909));
        Assert.IsTrue(town.WaitUntil(() => town.Dialog.ConversationOpen, 60));
        Assert.AreEqual((2019, 1), Now(town));
        Replies(town, 2, 6, 11, 17);
        Assert.AreEqual(CompanionStanding.Free, town.Session.QueryCompanion(virgil).Standing, "he left the party");
        Assert.IsTrue(town.WaitUntil(() => town.Flag(2449), 400), "the second tile");
        Assert.AreEqual(AreaMapChange.NpcChangeKind.DepartedByScript, town.PingNpcChange().Kind);

        var door = town.Land(new(102638, 116890));
        door.StartAi(); door.Frames(3);
        var cellar = QuestScenarioMapChangeRealDataTests.UseExit(door, site => site.DestinationRuntime == Cellar) ?? throw new AssertFailedException("the way down");
        using var _ = cellar;
        cellar.MakeCaster(); cellar.StartRound(); cellar.StartAi();
        // His killers (heartbeat 2034) turn on him; who strikes when is luck, so the blow that kills him is the test's.
        Assert.IsTrue(cellar.WaitUntil(() => cellar.Session.QueryDanger(virgil).State == DangerState.CombatFocus || cellar.Session.QueryNpcDead(virgil), 200), "they attack him");
        cellar.NpcsAct = false;
        if (!cellar.Session.QueryNpcDead(virgil)) Assert.IsTrue(cellar.Slay(virgil, null));

        cellar.EndFight();
        Assert.IsNull(cellar.CallSpirit(virgil));
        for (var talk = 1; talk <= 2; talk++) Assert.AreEqual(QuestHeardKind.Greeting, cellar.Ask(virgil).Kind, "script 1712 has no words for a spirit");
        Assert.IsTrue(cellar.IsOff(cellar.EntityOf(Joachim)), "Joachim is not here yet");
        Assert.IsNull(cellar.Raise(virgil));
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, VirgilRaised, 1), cellar.Ask(virgil));
        Assert.IsTrue(cellar.Flag(2388), "the line calls Joachim");
        Replies(cellar, 2, 6, 10, 13, 16, 19, 22, 25);
        Assert.AreEqual((VirgilRaised, 27), Now(cellar), "Joachim is not near yet: the talk goes on without him");
        cellar.NpcsAct = true;
        cellar.EndTalk();
        Assert.IsTrue(cellar.WaitUntil(() => !cellar.IsOff(cellar.EntityOf(Joachim)), 200), "Joachim comes (heartbeat 2035)");
        Assert.IsTrue(cellar.WaitUntil(() => cellar.CellOf(cellar.EntityOf(Joachim)) == new CellCoord(93, 97), 1500), $"at his place: {cellar.CellOf(cellar.EntityOf(Joachim))}");
        cellar.NpcsAct = false;
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, VirgilRaised, 1), cellar.Ask(virgil));
        Replies(cellar, 2, 6, 10, 13, 16, 19, 22);
        Assert.AreEqual((VirgilRaised, 24), Now(cellar));
        Replies(cellar, 25);
        Assert.AreEqual((Joachim, 1), Now(cellar), "the word goes to Joachim");
        Replies(cellar, 2, 6, 10, 17);
        Assert.AreEqual((VirgilRaised, 400), Now(cellar), "and back");
        Replies(cellar, 401);
        Assert.AreEqual((Joachim, 20), Now(cellar));
        Replies(cellar, 21, 25, 29, 33);
        Assert.AreEqual((VirgilRaised, 27), Now(cellar));
        Replies(cellar, 29);
        Assert.AreEqual((VirgilRaised, 61), Now(cellar), "he comes along again");
        Replies(cellar, 62);
        Assert.AreEqual(CompanionStanding.Following, cellar.Session.QueryCompanion(virgil).Standing);
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, VirgilRaised, 80), cellar.Ask(virgil), "the talk with a follower");
    }

    /// <summary>The 62 raisable bodies of ledger R6904-2 (James is on the main map and not among them) have an AI tick after it, as 0x4B58C0 queues one. Without <see cref="QuestWorld.UseResidency"/>, which the client always has, none of them would.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow("void-kerghans castle", 43)]
    [DataRow("bmc", 8)]
    [DataRow("wheel clan", 7)]
    [DataRow("wolf-cave", 1)]
    [DataRow("crash site cave", 1)]
    [DataRow("caladons sewers", 1)]
    [DataRow("ashbury haunted castle", 1)]
    public void A_raised_body_of_the_map_has_an_ai_tick(string map, int raisable)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, map, QuestWorld.MapStart(root, map));
        world.UseResidency(); world.StartRound(); world.StartAi();
        world.NpcsAct = false;
        List<string> lame = [];
        var raised = 0;
        foreach (var body in world.Ai.Scene.Npcs.Where(npc => AreaNpcWornArt.DeadInData(npc.Row)).ToArray())
        {
            // The hero comes near, as he must for the cast: the view loads the sector.
            world.PanView(body.Origin);
            world.Frames(3);
            world.Session.Heal(world.Session.Version, world.LifeOf(body.Entity), new LifeHeal { Full = true, Resurrect = true });
            if (world.Session.QueryNpcDead(body.Entity)) continue;
            raised++;
            world.Frames(100);
            if (world.Session.QueryAiTick(body.Entity) is null) lame.Add(body.Entity);
        }
        Assert.AreEqual(raisable, raised);
        Assert.AreEqual(0, lame.Count, $"without a tick: {string.Join(", ", lame)}");
    }

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static (int?, int?) Now(QuestWorld world) => (world.Dialog.Flow.VoiceStart?.DialogScript, world.Dialog.Open?.CurrentNode.Value);

    private static int Said(QuestWorld world, string line) => world.Log.Of("said").Count(said => said.Detail == line);

    private static void Replies(QuestWorld world, params int[] replies)
    {
        foreach (var reply in replies) Assert.IsTrue(world.Dialog.Choose(reply), $"reply {reply} at {Now(world)}");
    }
}
