using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the lines written for the dead and the raised that the installed data never lets anybody hear, each with its cause (docs/research/ledger/ARC-SCRIPT-6926.md): the script has no
/// death speech flag, it stands at no attachment point, or it runs while the NPC is still dead. Under the Steamwoven rules the spirits without the flag say their own words (docs/research/ledger/ARC-SCRIPT-6955.md), and the raises are corrected (docs/research/ledger/ARC-SCRIPT-6956.md).
/// Script and line numbers only, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioNeverHeardRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private static readonly CellCoord CrashSite = new(92958, 82592);

    private static readonly (string? Map, int X, int Y, int Talk, int Dying, int Raised)[] Companions =
    [
        ("wheel clan", 480, 224, 1758, 2263, 1839),
        (Main, 70245, 92172, 1677, 2270, 1855),
        (Main, 32343, 62443, 1358, 2161, 1858),
        ("qintarra", 1976, 2060, 1074, 2175, 1874),
        ("t'sen-ang", 2042, 1999, 1649, 2264, 1886),
        (null, 0, 0, 1646, 2266, 2265),
        ("dernholm pits", 355, 303, 1647, 2276, 2275),
        (Main, 75474, 20073, 1645, 2278, 2277),
        (null, 0, 0, 2834, 2836, 2835),
        ("void", 1190, 1052, 1114, 2868, 2871),
        ("void", 907, 850, 1113, 2870, 2872),
        (Main, 79148, 105635, 2886, 2888, 2887),
        ("qintarra", 2039, 1991, 1381, 2128, 3095),
    ];

    public static IEnumerable<object?[]> CompanionsInBothModes => from rules in new[] { RuleMode.Original, RuleMode.Steamwoven } from of in Companions select new object?[] { rules, of.Map, of.X, of.Y, of.Talk, of.Dying, of.Raised };

    /// <summary>The companions with a script for their raise only: each has a line for its spirit (condition "is dead", line 16) and no death speech flag, so the called spirit says the general line under Original, its own under Steamwoven.</summary>
    [TestMethod, TestCategory("RealData")]
    [DynamicData(nameof(CompanionsInBothModes))]
    public void The_spirit_of_a_companion_with_a_raise_only_says_its_line_in_Steamwoven_only(RuleMode rules, string? map, int x, int y, int talk, int dying, int raised)
    {
        if (Root() is not { } root) return;
        // Two whose town is the centre of Tarant, which stopped the frame before #6929 was fixed, follow the hero at the Crash Site instead.
        using var world = QuestWorld.Open(root, map ?? Main, map is null ? CrashSite : new CellCoord(x + 2, y), premade: "human-male");
        world.UseRules(rules);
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
        if (rules == RuleMode.Original) { OnlyGreets(world, npc); return; }
        for (var time = 1; time <= 2; time++)
        {
            Assert.AreEqual(new QuestHeard(QuestHeardKind.Line, raised, 16), world.Ask(npc), $"talk {time}");
            Assert.IsNull(world.Dialog.Open, "a line over the head, no window");
        }
        Assert.AreEqual(raised, world.Use.Slot(new(world.MapNumber, npc), ScrPoint.Dialog)?.Script, "the script of his raise stays");
        // The thanks and the offer after a raise are played in QuestScenarioCompanionsAfterDeathRealDataTests, after the call of the spirit.
    }

    /// <summary>Dr. Fenwick of Tarant has words for his spirit (1072, line 178) and no death speech flag. Under Steamwoven they are a window, whose replies end the talk or lead to his other words for the dead (185); then he can be asked again.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_spirit_of_dr_fenwick_says_his_words_in_Steamwoven_only(RuleMode rules)
    {
        if (Root() is not { } root) return;
        using var world = Open(root, Main, new(61978, 65597), rules);
        world.NpcsAct = false;
        var fenwick = world.EntityOf(1072);
        Assert.IsTrue(world.Slay(fenwick, null));
        Assert.IsNull(world.CallSpirit(fenwick));
        if (rules == RuleMode.Original) OnlyGreets(world, fenwick);
        else
        {
            Assert.AreEqual(Window(1072, 178), world.Ask(fenwick));
            Assert.AreEqual(default(QuestHeard), world.Answer(fenwick, 182), "nothing of the living man's talk");
            world.SetFlag(1057, true); // the hero has asked about the giant
            Assert.AreEqual(Window(1072, 178), world.Ask(fenwick));
            Assert.AreEqual(Window(1072, 185), world.Answer(fenwick, 179));
            Assert.IsTrue(world.Flag(1054), "he has told that the giant is a hoax");
            Assert.AreEqual(default(QuestHeard), world.Answer(fenwick, 187), "nothing of the living man's talk");
        }
        Assert.IsNull(world.Raise(fenwick));
        var heard = world.Ask(fenwick);
        Assert.AreEqual((QuestHeardKind.Window, 1072), (heard.Kind, heard.Script), "raised he talks as before");
        Assert.AreNotEqual(178, heard.Line, "the words of the living man");
    }

    /// <summary>Elder Joachim, the one an evil hero meets in Caladon, has words for his spirit (1863, line 60) and no death speech flag. Under Steamwoven they are a window, once; then he has his last line (69), where the installed script names a reply of the hero's (65).</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_spirit_of_joachim_for_an_evil_hero_says_his_words_in_Steamwoven_only(RuleMode rules)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, new CellCoord(102727, 116894), premade: "human-male");
        world.UseRules(rules);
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
        if (rules == RuleMode.Original) OnlyGreets(world, here);
        else
        {
            Assert.AreEqual(Window(1863, 60), world.Ask(here));
            Assert.AreEqual(Window(1863, 64), world.Answer(here, 61));
            Assert.AreEqual(default(QuestHeard), world.Answer(here, 65), "nothing of the living man's talk");
            for (var talk = 1; talk <= 2; talk++) Assert.AreEqual(new QuestHeard(QuestHeardKind.Line, 1863, 69), world.Ask(here), $"talk {talk}");
        }
        Assert.IsNull(world.Raise(here));
        Assert.AreEqual(Window(1863, 1), world.Ask(here), "raised he talks as before");
    }

    /// <summary>
    /// Vollinger's talk after a raise (2273) stands at the raise point too: as installed it runs while he is still dead, says its line for the dead (16) and refuses the raise, so his lines for the raised (1 to 11, 17) stay unheard. Under Steamwoven
    /// he is raised; what the follower then says is played in <see cref="QuestScenarioCompanionsAfterDeathRealDataTests"/>, one who never followed talks as before.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void Vollinger_refuses_every_raise_in_Original_only(RuleMode rules, bool follows)
    {
        if (Root() is not { } root) return;
        using var world = Open(root, Main, new(79106, 105626), rules);
        world.NpcsAct = false;
        var vollinger = world.EntityOf(1650);
        if (follows) Assert.IsTrue(world.Join(vollinger));
        Assert.IsTrue(world.Slay(vollinger, null));
        Assert.IsNull(world.CallSpirit(vollinger));
        OnlyGreets(world, vollinger);
        if (rules == RuleMode.Steamwoven)
        {
            Assert.IsNull(world.Raise(vollinger));
            Assert.AreEqual((0, 1650), (world.Log.Of("said").Count(said => said.Detail == "2273:16"), world.Ask(vollinger).Script));
            return;
        }
        for (var raise = 1; raise <= 2; raise++)
        {
            StringAssert.Contains(world.Raise(vollinger), "Message:605", "the raise is refused");
            Assert.IsTrue(world.Session.QueryNpcDead(vollinger));
            Assert.AreEqual(raise, world.Log.Of("said").Count(said => said.Detail == "2273:16"));
        }
    }

    /// <summary>
    /// Jyheirad's raise script (2717) asks for his thanks (2715, line 230) while he is still dead, and 2715 has no death speech flag: as installed he is raised, silent, and greets the hero as a stranger. Under Steamwoven the thanks open by
    /// themselves a second later, once; when something ends that talk before the reply, they open at the next one. The script runs once.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void Jyheirad_thanks_once_he_stands_in_Steamwoven_only(RuleMode rules, bool cutOff)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, "pit of fires", new CellCoord(98, 89), premade: "human-male");
        world.UseRules(rules);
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
        Assert.IsTrue(world.Flag(2630));
        if (rules == RuleMode.Steamwoven)
        {
            Assert.IsTrue(world.WaitUntil(() => world.Dialog.Open?.CurrentNode.Value == 230, 200), "the thanks open by themselves");
            if (cutOff) { world.EndTalk(); Assert.AreEqual(Window(2715, 230), world.Ask(jyheirad), "the thanks at the next talk"); }
        }
        else
        {
            world.Frames(100);
            Assert.IsFalse(world.Dialog.ConversationOpen, "no thanks");
        }
        if (rules == RuleMode.Steamwoven) Assert.AreEqual(default(QuestHeard), world.Answer(jyheirad, 231));
        for (var talk = 1; talk <= 2; talk++) Assert.AreEqual(Window(2715, 1), world.Ask(jyheirad), $"talk {talk}");
        world.EndTalk();
        world.SetFlag(2630, false);
        Assert.IsTrue(world.Slay(jyheirad, null));
        Assert.IsNull(world.Raise(jyheirad), "a second raise");
        world.Frames(100);
        Assert.IsFalse(world.Dialog.ConversationOpen || world.Flag(2630), "his raise script removed itself at the first");
    }

    /// <summary>As installed Sogg Mead Mug has no dying script, so nothing gives him the script written for his raise (2271, by 2272): he comes back as he was. What he says under Steamwoven is played in
    /// <see cref="QuestScenarioCompanionsAfterDeathRealDataTests"/>; one who never followed comes back as he was there too.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void Sogg_comes_back_with_the_talk_he_had(RuleMode rules, bool follows)
    {
        if (Root() is not { } root) return;
        using var world = Open(root, Main, new(90241, 84191), rules);
        world.NpcsAct = false;
        var sogg = world.EntityOf(1644);
        if (follows) Assert.IsTrue(world.Join(sogg));
        Assert.IsTrue(world.Slay(sogg, null));
        Assert.AreEqual(rules == RuleMode.Original ? 0 : 1, world.Log.Of("dying").Count);
        Assert.IsNull(world.CallSpirit(sogg));
        OnlyGreets(world, sogg);
        Assert.IsNull(world.Raise(sogg));
        Assert.AreEqual(1644, world.Ask(sogg).Script);
    }

    /// <summary>
    /// Gilbert Bates has a script for his raise (1051) that stands nowhere. Under Steamwoven it runs: a line by what he thinks of the hero, kind (2) or bitter (1), and the flag of his death (1009, set by 1037) goes off. The installed script would reset
    /// the global variable of that number, which counts the fights won in the Pit of the Isle of Despair.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 100, 0)]
    [DataRow(RuleMode.Steamwoven, 100, 2)]
    [DataRow(RuleMode.Steamwoven, 10, 1)]
    public void Bates_says_his_line_at_his_raise_in_Steamwoven_only(RuleMode rules, int reaction, int line)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, "bates mansion lev 2", new CellCoord(97, 82), premade: "human-male");
        world.UseRules(rules);
        world.MakeCaster(); world.RaiseStory(2); world.SetVariable(1009, 3);
        world.NpcsAct = false;
        var bates = world.EntityOf(1937);
        world.StartRound(); world.StartAi(); world.Frames(5);
        for (var raise = 1; raise <= 2; raise++)
        {
            Assert.IsTrue(world.Slay(bates, null));
            Assert.IsTrue(world.Flag(1009), "his death is known");
            var sides = world.Ai.RaisedFacts(bates)!.Reaction!.Value;
            Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.SetReaction(world.Session.Version, bates, sides.Npc, sides.Pc, reaction).Disposition);
            Assert.IsNull(world.Raise(bates));
            CollectionAssert.AreEqual(line == 0 ? [] : Enumerable.Repeat($"1051:{line}", raise).ToArray(), world.Log.Of("said").Where(said => said.Detail.StartsWith("1051:", StringComparison.Ordinal)).Select(said => said.Detail).ToArray());
            Assert.AreEqual((rules == RuleMode.Original, 3), (world.Flag(1009), world.Session.QueryGlobalVariable(1009)), "the mark of his death, and the fights won in the Pit");
        }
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

    private static QuestHeard Window(int script, int node) => new(QuestHeardKind.Window, script, node);

    private static QuestWorld Open(string root, string map, CellCoord hero, RuleMode rules = RuleMode.Steamwoven)
    {
        var world = QuestWorld.Open(root, map, hero, premade: "human-male");
        world.UseRules(rules);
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
