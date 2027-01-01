using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenarios (<c>DAT_ROOT</c>, the game folder): the called spirits of the town and story NPCs (issue 6924), each compared with its installed script: the first line, every reply on the way with what it changes, the second
/// call. The table of the entries is docs/research/ledger/ARC-SCRIPT-6924.md. Numbers only, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioStorySpiritsRealDataTests
{
    private const string Main = "arcanum1-024-fixed";

    private static CalledSpiritScene? Open(string map, int x, int y, Action<QuestWorld>? stage = null)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return new(root, map, new(x, y), scene => stage?.Invoke(scene.World));
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    /// <summary>The NPC of the dialog script stands on the map, the hero beside it kills it (what the death changes is compared) and calls the spirit.</summary>
    private static void KillAndCall(CalledSpiritScene s, int script, string death = "")
    {
        s.Of(script);
        s.Still(() => s.Here && !s.Dead);
        s.Near();
        Assert.AreEqual(death, s.Changes(s.Kill), "the death");
        s.Silent();
        s.Call();
    }

    [TestMethod, TestCategory("RealData")]
    public void Ristezze_shows_tarant_and_then_knows_no_more()
    {
        using var s = Open(Main, 90229, 84156); if (s is null) return;
        KillAndCall(s, 1040);
        Assert.AreEqual("1040:485", s.Talk());
        Assert.AreEqual("486>491 492>497 498>503 504>509 510>515 [area 21, quest 1011 Accepted, story 1] 516>end", s.Say(486, 492, 498, 504, 510, 516));
        Assert.AreEqual("said 1040:519", s.Talk());
        Assert.AreEqual("said 1040:519", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Professor_James_warns_and_a_rude_hero_pays()
    {
        using var s = Open(Main, 45521, 65387); if (s is null) return;
        s.Of(2284);
        // He lies there from the start; the ghost of the place speaks to the hero first.
        s.Still(() => s.World.Dialog.ConversationOpen);
        Assert.IsTrue(s.Dead);
        s.Near(); s.Silent(); s.Call();
        Assert.AreEqual("2284:50", s.Talk());
        Assert.AreEqual("52>90 [alignment -25] 91>100 101>60 62>end", s.Say(52, 91, 101, 62));
        Assert.AreEqual("2284:50", s.CalledAgain());
        Assert.AreEqual("51>90 91>100 102>end", s.Say(51, 91, 102));
    }

    [TestMethod, TestCategory("RealData")]
    public void Charles_Brehgo_speaks_first_when_the_hero_comes_in()
    {
        using var s = Open("crash site cave", 2085, 2020); if (s is null) return;
        s.Of(2789);
        s.Still(() => s.Dead);
        // The tile by the entrance arms the tile before the body.
        Assert.IsTrue(s.World.WalkTo(new(2087, 2020)));
        Assert.IsFalse(s.Spirit);
        s.World.Place(new(2068, 2009));
        var seen = s.World.Log.Of("said").Count;
        Assert.IsTrue(s.World.WalkTo(new(2068, 2006)));
        Assert.IsTrue(s.World.WaitUntil(() => s.Spirit, 100), "the script's spell, not the hero's");
        Assert.AreEqual("2789:1", s.World.Log.Of("said").Skip(seen).Single().Detail);
        s.Near();
        Assert.AreEqual("2789:2", s.Talk());
    }

    [TestMethod, TestCategory("RealData")]
    public void Charles_Brehgo_is_free_when_the_priest_is_dead()
    {
        using var s = Open("crash site cave", 2070, 2003); if (s is null) return;
        s.Of(2789); s.Still(() => s.Dead); s.Call();
        Assert.AreEqual("flag 2642", s.Changes(() => Assert.AreEqual("2789:2", s.Talk())));
        Assert.AreEqual("3>22 23>32 [area 67, quest 1158 Mentioned] 33>42 45>end [quest 1158 Accepted]", s.Say(3, 23, 33, 45));
        Assert.AreEqual("2789:2", s.CalledAgain());
        s.Leave();
        s.World.SetFlag(2643, true); s.World.SetQuest(1158, SessionQuestState.Achieved);
        Assert.AreEqual("2789:2", s.Talk());
        Assert.AreEqual("7>112 [quest 1158 Completed] 113>122 [flag 2645] 123>end", s.Say(7, 113, 123));
        Assert.AreEqual("2789:210", s.CalledAgain());
        Assert.AreEqual("211>220 221>230 231>end", s.Say(211, 221, 231));
    }

    [TestMethod, TestCategory("RealData")]
    public void Charles_Brehgo_names_his_friend_and_is_cheated()
    {
        using var s = Open("crash site cave", 2070, 2003); if (s is null) return;
        s.Of(2789); s.Still(() => s.Dead); s.Call();
        s.Talk();
        Assert.AreEqual("3>22 23>32 [area 67, quest 1158 Mentioned] 35>end [quest 1158 Accepted]", s.Say(3, 23, 35));
        s.World.SetFlag(2644, true); // the priest told his side
        Assert.AreEqual("2789:2", s.Talk());
        Assert.AreEqual("5>142 143>152 162>172 173>182 [area 66, flag 2647] 183>end", s.Say(5, 143, 162, 173, 183));
        s.World.SetQuest(1159, SessionQuestState.Completed);
        Assert.AreEqual("2789:2", s.Talk());
        Assert.AreEqual("19>200 201>end [quest 1158 Botched]", s.Say(19, 201));
        Assert.AreEqual("2789:250", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Simon_Fahrkus_stays_without_a_spell_until_he_has_his_answer()
    {
        using var s = Open(Main, 92825, 84704, world => world.SetFlag(2647, true)); if (s is null) return;
        s.Of(2792); s.Still(() => s.Here && !s.Dead); s.Near();
        Assert.AreEqual("", s.Changes(s.Kill));
        Assert.IsTrue(s.World.WaitUntil(() => s.Spirit, 200), "his death's script casts the spell");
        Assert.AreEqual("2792:180", s.Talk());
        Assert.AreEqual("181>190 191>end said 200", s.Say(181, 191));
        Assert.IsFalse(s.Spirit, "the last reply lets him go");
        s.Silent(); s.Call();
        Assert.AreEqual("2792:180", s.Talk());
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(7, "173>188 189>192 193>end", "")]
    [DataRow(8, "171>178 179>182 [area 17, area 6] 183>end", "171,177")]
    [DataRow(9, "175>end", "")]
    public void Gaylin_shows_qintarra_when_the_story_asks_for_it(int story, string way, string again)
    {
        using var s = Open(Main, 90216, 84110, world => world.RaiseStory(story)); if (s is null) return;
        SessionCreatedObject? Made() => s.Session.QueryCreatedObjects(new(s.World.MapNumber)).FirstOrDefault(o => o.Kind == SessionCreatedKind.Critter && o.Prototype == 17139);
        s.Still(() => Made() is not null); // she is the template of a monster generator
        s.Npc = Made()!.Entity;
        s.Near(); s.Kill(); s.Silent(); s.Call();
        Assert.AreEqual("2816:170", s.Talk());
        Assert.AreEqual(way, s.Say([.. way.Split(' ').Where(w => w.Contains('>')).Select(w => int.Parse(w.Split('>')[0]))]));
        Assert.AreEqual("2816:170", s.CalledAgain());
        if (again.Length > 0) Assert.AreEqual(again, string.Join(",", s.Offered));
    }

    [TestMethod, TestCategory("RealData")]
    public void Pelonious_Schuyler_speaks_only_in_the_seance_of_his_son()
    {
        using var s = Open("pschuylers lev 3-fixed", 95, 79, world => { world.RaiseStory(1); world.SetQuest(1010, SessionQuestState.Accepted); world.SetQuest(1011, SessionQuestState.Accepted); world.GiveItem(2804, 2804); });
        if (s is null) return;
        var son = s.Of(1049);
        var father = s.Of(1054);
        s.Still(() => s.Dead);
        s.Near(); s.Call();
        Assert.AreEqual("said 1054:55", s.Talk());
        s.Release();
        s.Npc = son; s.Near();
        Assert.AreEqual("1049:1", s.Talk());
        Assert.AreEqual("2>10 15>20 24>28 35>38 42>46 47>50 52>56 57>65 66>74 75>83 86>90 91>94 99>103", s.Say(2, 15, 24, 35, 42, 47, 52, 57, 66, 75, 86, 91, 99));
        Assert.AreEqual("104>208 209>110 111>274 [flag 2345, rumor 2036] 275>247 248>250 251>253 254>256 257>end", s.Say(104, 209, 111, 275, 248, 251, 254, 257));
        s.Npc = father;
        Assert.IsTrue(s.World.WaitUntil(() => s.Spirit, 200), "the son calls him");
        s.Near();
        Assert.AreEqual("flag 2070", s.Changes(() => Assert.AreEqual("1054:1", s.Talk())));
        Assert.AreEqual("2>10 11>20 21>30 31>40 41>50 [flag 1022, quest 1010 Completed, quest 1011 Completed, rumor 2038, story 2] 51>end [no flag 2345]", s.Say(2, 11, 21, 31, 41, 51));
        Assert.IsFalse(s.Spirit);
        s.Silent(); s.Call();
        Assert.AreEqual("said 1054:53", s.Talk());
    }

    [TestMethod, TestCategory("RealData")]
    public void Gilbert_Bates_tells_his_story_and_marks_the_mines_and_ashbury()
    {
        using var s = Open("bates mansion lev 2", 97, 85, world =>
        {
            world.RaiseStory(2); world.SetQuest(1012, SessionQuestState.Accepted); world.SetQuest(1013, SessionQuestState.Mentioned); world.SetQuest(1015, SessionQuestState.Mentioned); world.SetFlag(1007, true); world.GiveItem(2804, 2804);
        });
        if (s is null) return;
        KillAndCall(s, 1937, "flag 1009, story 3");
        Assert.AreEqual("1047:940", s.Talk());
        Assert.AreEqual("941>1500 [quest 1012 Completed] 1501>1502 1503>1504 1505>1506 1507>1508 1509>1510 1511>1512 1513>1514 1515>1516 1517>1518 1519>950 951>960 [area 7, flag 1024, story 4] 961>965 [area 8, flag 1008] 966>end",
            s.Say(941, 1501, 1503, 1505, 1507, 1509, 1511, 1513, 1515, 1517, 1519, 951, 961, 966));
        Assert.AreEqual("1047:940", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Gilbert_Bates_has_only_the_general_line_before_the_story_reaches_him()
    {
        using var s = Open("bates mansion lev 2", 97, 85); if (s is null) return;
        s.Of(1937); s.Still(() => s.Here); s.Near(); s.Kill(); s.Call();
        Assert.AreEqual(CalledSpiritScene.General, s.Talk());
    }

    [TestMethod, TestCategory("RealData")]
    public void Thorvald_shows_the_wheel_clan_and_hears_the_threats()
    {
        using var s = Open(Main, 20704, 55926); if (s is null) return;
        KillAndCall(s, 1066, "flag 1052, quest 1042 Botched");
        Assert.AreEqual("1066:743", s.Talk());
        Assert.AreEqual("744>749 750>755 756>760 [rumor 2026] 761>773 779>789 790>799 [area 9, flag 1040, flag 2701, quest 1015 Completed, story 7] 800>809 810>819 820>826 [flag 1035, flag 2526, rumor 2027] 827>830 831>833 "
            + "834>842 [alignment -2] 843>846 [alignment -10] 848>end [alignment -20]", s.Say(744, 750, 756, 761, 779, 790, 800, 810, 820, 827, 831, 834, 843, 848));
        // With the spectacles named (flag 1035) his script leaves the dead to the general line.
        Assert.AreEqual(CalledSpiritScene.General, s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Randver_tells_of_his_father_once()
    {
        using var s = Open("wheel clan", 482, 225); if (s is null) return;
        KillAndCall(s, 1067, "flag 2691");
        Assert.AreEqual("1067:544", s.Talk());
        Assert.AreEqual("545>548 549>552 553>556 557>560 561>564 565>568 569>end", s.Say(545, 549, 553, 557, 561, 565, 569));
        Assert.AreEqual("said 1067:570", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Loghaire_the_exile_shows_stillwater_once()
    {
        using var s = Open("wheel clan", 90, 380, world => world.SetQuest(1017, SessionQuestState.Accepted)); if (s is null) return;
        KillAndCall(s, 1071, "flag 2737");
        Assert.AreEqual("1071:367", s.Talk());
        Assert.AreEqual("368>371 372>374 375>377 378>380 381>383 384>386 [area 10, quest 1017 Completed, quest 1018 Accepted, story 8] 387>end", s.Say(368, 372, 375, 378, 381, 384, 387));
        Assert.AreEqual("said 1071:388", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Myrth_shows_qintarra_and_the_pass()
    {
        using var s = Open(Main, 76074, 48126, world => { world.RaiseStory(8); world.SetQuest(1018, SessionQuestState.Accepted); world.SetQuest(1043, SessionQuestState.Accepted); }); if (s is null) return;
        KillAndCall(s, 1076);
        Assert.AreEqual("1076:372", s.Talk());
        CollectionAssert.AreEqual(new[] { 373, 374, 375 }, s.Offered);
        Assert.AreEqual("375>376 377>378 379>380 381>387 388>389 390>391 392>393 394>395 [area 17, area 6, quest 1018 Completed, story 9] 396>end", s.Say(375, 377, 379, 381, 388, 390, 392, 394, 396));
        Assert.AreEqual("1076:372", s.CalledAgain());
        CollectionAssert.AreEqual(new[] { 373, 375 }, s.Offered, "the question of the way is asked only at that stage");
    }

    [TestMethod, TestCategory("RealData")]
    public void Hippington_gives_the_trap_and_the_bait()
    {
        using var s = Open(Main, 76021, 48102, world => world.SetQuest(1043, SessionQuestState.Accepted)); if (s is null) return;
        KillAndCall(s, 1068);
        Assert.AreEqual("1068:390", s.Talk());
        Assert.AreEqual("391>397 [item 5609 1] 398>400 [item 3610 1, rumor 2028] 401>405 406>end", s.Say(391, 398, 401, 406));
        Assert.AreEqual("1068:390", s.CalledAgain());
        CollectionAssert.AreEqual(new[] { 394 }, s.Offered);
    }

    [TestMethod, TestCategory("RealData")]
    public void Hippington_hears_of_the_giant_and_of_the_rabbit()
    {
        using var s = Open(Main, 76021, 48102, world => { world.SetQuest(1043, SessionQuestState.Accepted); world.SetFlag(1057, true); world.SetFlag(1054, true); }); if (s is null) return;
        KillAndCall(s, 1068);
        Assert.AreEqual("1068:390", s.Talk());
        Assert.AreEqual("392>430 [flag 2125, rumor 2029] 431>end", s.Say(392, 431));
        Assert.AreEqual("1068:390", s.Talk());
        Assert.AreEqual("393>435 436>301 302>307 308>end", s.Say(393, 436, 302, 308));
        Assert.AreEqual("1068:390", s.CalledAgain());
        CollectionAssert.AreEqual(new[] { 392, 394 }, s.Offered);
    }

    [TestMethod, TestCategory("RealData")]
    public void Raven_tells_nothing()
    {
        using var s = Open("qintarra", 1978, 2062, world => world.RaiseStory(9)); if (s is null) return;
        KillAndCall(s, 1074);
        Assert.AreEqual("1074:960", s.Talk());
        Assert.AreEqual("961>963 964>966 967>969 970>972 973>972 974>end", s.Say(961, 964, 967, 970, 973, 974));
        Assert.AreEqual("said 1074:975", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Wrath_gives_evidence_and_is_not_raised()
    {
        using var s = Open("qintarra", 1963, 1999, world => world.SetFlag(2144, true)); if (s is null) return;
        s.Of(1405); s.Still(() => s.Dead); // the poison is his heartbeat's
        s.Near(); s.Silent(); s.Call();
        Assert.AreEqual("1405:80", s.Talk());
        Assert.AreEqual("81>90 91>100 [flag 2161, rumor 2133] 101>110 [flag 2162] 119>end", s.Say(81, 91, 101, 119));
        s.World.SetFlag(2166, true);
        Assert.AreEqual("1405:80", s.CalledAgain());
        Assert.AreEqual("81>90 92>120 121>end", s.Say(81, 92, 121));
        NotRaised(s);
    }

    [TestMethod, TestCategory("RealData")]
    public void Min_Gorad_tells_of_the_void()
    {
        using var s = Open("t'sen-ang", 1937, 1957, world => { world.RaiseStory(14); world.SetQuest(1016, SessionQuestState.Accepted); }); if (s is null) return;
        KillAndCall(s, 1087, "flag 1097, quest 1025 Botched");
        Assert.AreEqual("1087:460", s.Talk());
        Assert.AreEqual("461>465 [flag 2000, quest 1016 Completed, rumor 2104, story 15] 466>468 470>475 476>end", s.Say(461, 466, 470, 476));
        Assert.AreEqual("1087:460", s.CalledAgain());
    }

    [TestMethod, TestCategory("RealData")]
    public void Pelojian_comes_by_himself_after_the_runes_and_goes_to_his_rest()
    {
        using var s = Open(Main, 28390, 31171, world => { world.SetFlag(2552, true); world.SetQuest(1139, SessionQuestState.Accepted); }); if (s is null) return;
        s.Of(1921);
        Assert.IsTrue(s.World.WaitUntil(() => s.World.Dialog.ConversationOpen, 600), "he speaks first");
        Assert.AreEqual((1921, 1), s.Now);
        Assert.IsTrue(s.Dead && s.Spirit);
        Assert.AreEqual(SessionQuestState.Completed, s.Session.QueryQuest(1139)?.State);
        Assert.AreEqual("2>5 6>9 10>16 17>25 [area 22] 26>30 31>33 34>16 18>36 37>39 40>16 19>42 43>16 20>45 46>16 21>48 49>end [flag 2553]", s.Say(2, 6, 10, 17, 26, 31, 34, 18, 37, 40, 19, 43, 20, 46, 21, 49));
        Assert.IsTrue(s.World.WaitUntil(() => !s.Spirit, 400), "he goes");
        s.Silent(); s.Call();
        Assert.AreEqual("said 1921:51", s.Talk());
        NotRaised(s);
    }

    [TestMethod, TestCategory("RealData")]
    public void Pelojian_called_before_the_runes_is_silent()
    {
        using var s = Open(Main, 28390, 31171); if (s is null) return;
        s.Of(1921); s.Still(() => s.Dead); s.Call();
        Assert.AreEqual("said 1921:52", s.Talk());
    }

    [TestMethod, TestCategory("RealData")]
    public void Of_the_two_women_of_caladon_only_the_first_asked_tells()
    {
        using var s = Open(Main, 102572, 116854, world => world.SetFlag(2537, true)); if (s is null) return;
        s.Npc = s.World.EntityAt(new(102570, 116852))!;
        Assert.IsTrue(s.World.WaitUntil(() => s.Dead && s.Here, 200), "her heartbeat lays her body there");
        s.World.NpcsAct = false;
        s.World.Actions.Place(new(102641, 116870));
        var other = s.World.EntityAt(new(102641, 116868))!;
        Assert.IsTrue(s.World.WaitUntil(() => s.Session.QueryNpcDead(other), 600), "and the other's");
        s.Still(() => true);
        s.Call();
        Assert.AreEqual("2419:1", s.Talk());
        Assert.AreEqual("2>10 [flag 2214] 11>20 [flag 2536] 21>30 31>end", s.Say(2, 11, 21, 31));
        Assert.AreEqual(CalledSpiritScene.General, s.CalledAgain());
        NotRaised(s);
        s.Npc = other;
        s.Call();
        Assert.AreEqual(CalledSpiritScene.General, s.Talk());
        NotRaised(s);
    }

    /// <summary>His script has no return after the last line: in Original it runs on into the talk of the living, in Steamwoven he is silent (issue 6928).</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void Elder_Joachim_begs_and_then_falls_silent_in_Steamwoven_only(RuleMode rules)
    {
        using var s = Open("caladon-mafia underground", 106, 96, world => { world.UseRules(rules); world.SetFlag(2388, true); }); if (s is null) return;
        KillAndCall(s, 1912);
        Assert.AreEqual("1912:50", s.Talk());
        Assert.AreEqual("51>54 55>end", s.Say(51, 55));
        string[] heard = rules == RuleMode.Original ? ["1912:1"] : ["said 1912:59", "said 1912:59"];
        foreach (var answer in heard)
        {
            var seen = s.World.Log.Of("said").Count;
            Assert.AreEqual(answer, s.CalledAgain());
            Assert.AreEqual("1912:59", s.World.Log.Of("said").Skip(seen).Single().Detail);
        }
    }

    private static void NotRaised(CalledSpiritScene s)
    {
        s.Leave(); s.Release();
        StringAssert.Contains(s.World.Raise(s.Npc), "Message:605", "the raise is refused");
        Assert.IsTrue(s.Dead);
    }
}
