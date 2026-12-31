using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the lines written for the dead and the raised that the installed data never lets anybody hear, each with its cause (docs/research/ledger/ARC-SCRIPT-6926.md): the script has no
/// death speech flag, it stands at no attachment point, or it runs while the NPC is still dead. Script and line numbers only, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioNeverHeardRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private static readonly CellCoord CrashSite = new(92958, 82592);

    /// <summary>The companions with a script for their raise only: each has a line for its spirit (condition "is dead") and no death speech flag, so the called spirit says the general line.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow("wheel clan", 480, 224, 1758, 2263, 1839)]
    [DataRow(Main, 70245, 92172, 1677, 2270, 1855)]
    [DataRow(Main, 32343, 62443, 1358, 2161, 1858)]
    [DataRow("qintarra", 1976, 2060, 1074, 2175, 1874)]
    [DataRow("t'sen-ang", 2042, 1999, 1649, 2264, 1886)]
    [DataRow(null, 0, 0, 1646, 2266, 2265)]
    [DataRow("dernholm pits", 355, 303, 1647, 2276, 2275)]
    [DataRow(Main, 75474, 20073, 1645, 2278, 2277)]
    [DataRow(null, 0, 0, 2834, 2836, 2835)]
    [DataRow("void", 1190, 1052, 1114, 2868, 2871)]
    [DataRow("void", 907, 850, 1113, 2870, 2872)]
    [DataRow(Main, 79148, 105635, 2886, 2888, 2887)]
    [DataRow("qintarra", 2039, 1991, 1381, 2128, 3095)]
    public void The_spirit_of_a_companion_with_a_raise_only_says_the_general_line(string? map, int x, int y, int talk, int dying, int raised)
    {
        if (Root() is not { } root) return;
        // Two whose town is the centre of Tarant, which stopped the frame before #6929 was fixed, follow the hero at the Crash Site instead.
        using var world = QuestWorld.Open(root, map ?? Main, map is null ? CrashSite : new CellCoord(x + 2, y), premade: "human-male");
        world.MakeCaster();
        foreach (var flag in new[] { 1050, 2616, 2158 }) world.SetFlag(flag, true); // the stages in which King Loghaire and Waromon appear
        world.RaiseStory(17); // and Franklin Payne and Raven
        string npc;
        if (map is null) { npc = world.AddCompanion(talk); world.StartRound(); world.StartAi(); }
        else
        {
            world.StartRound(); world.StartAi();
            npc = world.EntityOf(talk);
            Assert.IsTrue(world.WaitUntil(() => !world.IsOff(npc), 200), "he is in play");
            Assert.IsTrue(world.Join(npc));
        }
        world.NpcsAct = false;
        Assert.IsTrue(world.Slay(npc, null));
        Assert.AreEqual(1, world.Log.Of("dying").Count(run => run.Subject == talk.ToString() && run.Detail.StartsWith(dying + " ", StringComparison.Ordinal)), "the dying script, which gives him the script of his raise");
        var program = world.Content.Script(raised).Program!;
        Assert.AreEqual((ScrCatalogue.Condition.IsDead, 0u), (program.Lines[0].Condition.Type, program.FileFlags & ScrCatalogue.FileFlag.DeathSpeech), "a line for the dead, and no flag that lets them speak");
        world.EndFight(); // the beasts of the void break the hero's cast
        Assert.IsNull(world.CallSpirit(npc));
        OnlyGreets(world, npc);
    }

    /// <summary>Two townspeople of Tarant and Caladon with a line for their spirit and no death speech flag: Dr. Fenwick (1072, line 178), and Elder Joachim for an evil hero (1863, line 60).</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_spirit_of_dr_fenwick_says_the_general_line()
    {
        if (Root() is not { } root) return;
        using var world = Open(root, Main, new(61978, 65597));
        world.NpcsAct = false;
        var fenwick = world.EntityOf(1072);
        Assert.IsTrue(world.Slay(fenwick, null));
        Assert.IsNull(world.CallSpirit(fenwick));
        OnlyGreets(world, fenwick);
        Assert.IsNull(world.Raise(fenwick));
        Assert.AreEqual((QuestHeardKind.Window, 1072), (world.Ask(fenwick) is var heard ? heard.Kind : default, heard.Script), "raised he talks as before");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_spirit_of_joachim_for_an_evil_hero_says_the_general_line()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, new CellCoord(102727, 116894), premade: "human-male");
        world.MakeCaster();
        world.AddCompanion(1324); // he shows himself (heartbeat 2036) to a hero whom Virgil follows
        world.SetFlag(2010, true); world.SetFlag(2444, true); world.RaiseStory(15);
        world.StartRound(); world.StartAi();
        var joachim = world.Talk.Speakers.Where(speaker => speaker.ScriptId == 1863).Select(speaker => AreaConversationState.EntityId(speaker.Row)).ToArray();
        Assert.IsTrue(world.WaitUntil(() => joachim.Any(npc => !world.IsOff(npc)), 300), "he shows himself");
        world.NpcsAct = false;
        world.EndTalk();
        var here = joachim.First(npc => !world.IsOff(npc));
        world.Session.ChangeHeroAlignment(world.Session.Version, -2000);
        Assert.IsTrue(world.Slay(here, null));
        Assert.IsNull(world.CallSpirit(here));
        OnlyGreets(world, here);
    }

    /// <summary>
    /// Vollinger's raise script (2273) stands at the raise point itself: it runs while he is still dead, says its line for the dead (16) and refuses the raise. So nobody can raise him, and his lines for the raised (1 to 11, 17) stay unheard.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(true)]
    [DataRow(false)]
    public void Vollinger_refuses_every_raise_with_the_line_of_the_dead(bool follows)
    {
        if (Root() is not { } root) return;
        using var world = Open(root, Main, new(79106, 105626));
        world.NpcsAct = false;
        var vollinger = world.EntityOf(1650);
        if (follows) Assert.IsTrue(world.Join(vollinger));
        Assert.IsTrue(world.Slay(vollinger, null));
        Assert.IsNull(world.CallSpirit(vollinger));
        OnlyGreets(world, vollinger);
        for (var raise = 1; raise <= 2; raise++)
        {
            StringAssert.Contains(world.Raise(vollinger), "Message:605", "the raise is refused");
            Assert.IsTrue(world.Session.QueryNpcDead(vollinger));
            Assert.AreEqual(raise, world.Log.Of("said").Count(said => said.Detail == "2273:16"));
        }
    }

    /// <summary>Jyheirad's raise script (2717) asks for his thanks (2715, line 230) while he is still dead, and 2715 has no death speech flag: he is raised, silent, and greets the hero as a stranger. The script runs once.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Jyheirad_is_raised_without_his_thanks()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, "pit of fires", new CellCoord(98, 89), premade: "human-male");
        world.MakeCaster(); world.SetFlag(2629, true); // the hero has stepped in: the four are here and hurt (heartbeat 2716)
        world.StartRound(); world.StartAi();
        var jyheirad = world.EntityOf(2715);
        Assert.IsTrue(world.WaitUntil(() => !world.IsOff(jyheirad), 200));
        world.NpcsAct = false;
        Assert.IsTrue(world.Slay(jyheirad, null));
        world.EndFight();
        Assert.IsNull(world.CallSpirit(jyheirad));
        OnlyGreets(world, jyheirad);
        world.EndTalk();
        Assert.IsNull(world.Raise(jyheirad));
        Assert.IsFalse(world.Dialog.ConversationOpen, "no thanks");
        Assert.IsTrue(world.Flag(2630));
        for (var talk = 1; talk <= 2; talk++) Assert.AreEqual(new QuestHeard(QuestHeardKind.Window, 2715, 1), world.Ask(jyheirad));
        world.EndTalk();
        world.SetFlag(2630, false);
        Assert.IsTrue(world.Slay(jyheirad, null));
        Assert.IsNull(world.Raise(jyheirad), "a second raise");
        Assert.IsFalse(world.Dialog.ConversationOpen || world.Flag(2630), "his raise script removed itself at the first");
    }

    /// <summary>Sogg Mead Mug has no dying script, so nothing gives him the script written for his raise (2271, by 2272): he comes back as he was.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Sogg_comes_back_with_the_talk_he_had()
    {
        if (Root() is not { } root) return;
        using var world = Open(root, Main, new(90241, 84191));
        world.NpcsAct = false;
        var sogg = world.EntityOf(1644);
        Assert.IsTrue(world.Join(sogg));
        Assert.IsTrue(world.Slay(sogg, null));
        Assert.AreEqual(0, world.Log.Of("dying").Count);
        Assert.IsNull(world.CallSpirit(sogg));
        OnlyGreets(world, sogg);
        Assert.IsNull(world.Raise(sogg));
        Assert.AreEqual(1644, world.Ask(sogg).Script);
    }

    /// <summary>Scripts no object, prototype, tile or sector holds and no script that can run gives to anybody: Sogg's two, the raise of Gilbert Bates (1051) and the second raise of Virgil (1847).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Four_scripts_of_the_dead_and_the_raised_belong_to_nobody()
    {
        if (Root() is not { } root) return;
        using var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;
        var module = ModuleScripts.Read(stack);
        var reach = ScriptReach.From(module.Scripts, module.Roots.Concat(module.DialogOverrides), module.Dialogs).Scripts.ToHashSet();
        foreach (var script in new[] { 2271, 2272, 1051, 1847 })
        {
            Assert.IsTrue(module.Scripts.ContainsKey(script), $"{script} is installed");
            Assert.IsFalse(module.Roots.Contains(script) || module.DialogOverrides.Contains(script), $"{script} stands nowhere");
            Assert.IsFalse(reach.Contains(script), $"{script} is given to nobody");
        }
        foreach (var script in new[] { 2273, 2717, 1712, 1849 }) Assert.IsTrue(reach.Contains(script), $"{script} can run");
    }

    private static void OnlyGreets(QuestWorld world, string spirit)
    {
        for (var talk = 1; talk <= 2; talk++) Assert.AreEqual(QuestHeardKind.Greeting, world.Ask(spirit).Kind, $"{world.ScriptOf(spirit)}, talk {talk}");
    }

    private static QuestWorld Open(string root, string map, CellCoord hero)
    {
        var world = QuestWorld.Open(root, map, hero, premade: "human-male");
        world.MakeCaster(); world.StartRound(); world.StartAi(); world.Frames(2);
        return world;
    }

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }
}
