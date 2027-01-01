using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): every companion with words of its own after its death. Each one joins, dies in the party, is called as a spirit, is raised with room in the party, dies again and is raised when the
/// hero may lead no more, refuses and then takes the offer to return. What the player hears, who follows, which dialog script the companion has, the quests, the marks of its death and the ending slides are compared with the installed
/// scripts' own lines (docs/research/ledger/ARC-SCRIPT-6925.md). Ids only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioCompanionsAfterDeathRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private const int ThreeDeadFlag = 2048, DeadOfTheVoid = 1088;

    /// <summary>One companion. The numbers are dialog scripts, their lines and replies, global flags, quests and ending slides.</summary>
    /// <param name="Talk">Its dialog script when the scenario begins.</param>
    /// <param name="After">The dialog script its dying script gives it, whose lines and replies the next numbers are.</param>
    /// <param name="Thanks">The line of thanks of one that is back in the party.</param>
    public sealed record Companion(string Name, string Map, int X, int Y, int Talk, int After, int Thanks)
    {
        /// <summary>The spirit's line; 0: its script has no death speech flag and is played as installed, so only the general line of the dead is heard; null: no spirit comes (an animal).</summary>
        public int? Spirit { get; init; } = 0;
        /// <summary>The dialog script it has again after the thanks.</summary>
        public int? Then { get; init; }
        /// <summary>The offer: the node of the first talk with one that stayed behind, and of the next talk after a refusal; the replies that ask it back, the node after a refusal and after the join.</summary>
        public int Again { get; init; } = 7;
        public int Reply { get; init; } = 2;
        public int ReplyAgain { get; init; } = 8;
        public int Refused { get; init; } = 11;
        public int Joined { get; init; } = 5;
        /// <summary>What the last reply after the join brings: nothing, a line, or a window that opens again; then it has its own dialog at once and no thanks are said, or it keeps the dialog of the dead and says them at the next talk.</summary>
        public (QuestHeardKind Kind, int Line) Leave { get; init; }
        public bool ThanksLater { get; init; }
        /// <summary>The dialog script it stands on the map with, when <see cref="Talk"/> is one the story gave it since.</summary>
        public int? First { get; init; }
        /// <summary>The reply joins it whatever the number of followers is.</summary>
        public bool Forced { get; init; }
        /// <summary>It gives the thanks also when it stayed behind, and has its first dialog again: there is no offer.</summary>
        public bool NoOffer { get; init; }
        /// <summary>The thanks in the party float over others near as well (Torian Kel as installed).</summary>
        public bool ThanksOverAll { get; init; }
        /// <summary>What the first talk of its own is after it took the offer, where that is worth its number: as installed Dante has one line left for good, since the offer's flag is the one his living dialog has for "settled at home".</summary>
        public (QuestHeardKind Kind, int Line)? Later { get; init; }
        /// <summary>The hero's alignment it stays behind for: nobody else stands on its map who could fill the party.</summary>
        public int? Alone { get; init; }
        /// <summary>It came with the hero to the place X, Y from another window of the main map. Perriman's own place in Tarant stopped the frame before #6929 was fixed.</summary>
        public bool Away { get; init; }
        /// <summary>What sets the stage of the story: the flags, and the rest by hand.</summary>
        public int[] Flags { get; init; } = [];
        public Action<QuestWorld>? Stage { get; init; }
        /// <summary>What is done on the map before its first frame.</summary>
        public Action<QuestWorld>? Before { get; init; }
        /// <summary>The flag of its death, and whether a raise takes it off.</summary>
        public int? Mark { get; init; }
        public bool MarkComesOff { get; init; } = true;
        /// <summary>The slide of a living one and of a dead one at the end of the game; 0: none.</summary>
        public (int Living, int Dead)? Slides { get; init; }
        /// <summary>The quests its death fails, and whether a raise brings them back.</summary>
        public int[] Quests { get; init; } = [];
        public bool QuestsComeBack { get; init; }
        /// <summary>One of the three of the Void whose deaths are counted together.</summary>
        public bool Counted { get; init; }
        /// <summary>The rules it is played under: the words of Virgil (<see cref="ScrRuleProfile.RaisedVirgilLosesHisWords"/>), Dante, Waromon and Torian Kel (<see cref="ScrRuleProfile.RaisedCompanionOfferSlips"/>), the mark of Loghaire (<see cref="ScrRuleProfile.RaisedLoghaireCountsAsDead"/>), Magnus and Raven
        /// (<see cref="Arcanum.Data.Fixes.DataFixProfile.RaisedCompanionRefusalForgotten"/>), and the spirits of those with a raise script only (<see cref="ScrRuleProfile.SpiritWordsUnheard"/>) differ.</summary>
        public RuleMode Rules { get; init; } = RuleMode.Steamwoven;
        public override string ToString() => $"{Name} {Talk} {Rules}";
    }

    // The offer of the scripts made after the pattern with lines 20, 25 and 34.
    private static Companion Pattern(Companion of) => of with { Again = 25, ReplyAgain = 26, Refused = 15, Joined = 10 };

    private static void Story(QuestWorld world) => world.RaiseStory(40);

    public static readonly Companion[] Companions =
    [
        Pattern(new("Virgil", Main, 92959, 82594, 1324, 1849, 34) { Spirit = 20, Leave = (QuestHeardKind.Line, 34) }),
        Pattern(new("Virgil", Main, 92959, 82594, 1324, 1849, 30) { Spirit = 20, Leave = (QuestHeardKind.Line, 30), Rules = RuleMode.Original }),
        Pattern(new("Virgil, embittered", Main, 92959, 82594, 1324, 1841, 35) { Spirit = 20, Then = 1842, Flags = [2444] }) with { Again = 26, ReplyAgain = 27 },
        Pattern(new("Virgil, embittered", Main, 92959, 82594, 1324, 1841, 35) { Spirit = 20, Then = 1842, Flags = [2444], Rules = RuleMode.Original }) with { Again = 26, ReplyAgain = 27 },
        Pattern(new("Virgil after Caladon", Main, 92959, 82594, 1712, 1847, 34) { Spirit = 20, First = 1324, Flags = [2449] }),
        Pattern(new("Virgil after Caladon", Main, 92959, 82594, 1712, 1849, 30) { Spirit = 20, Leave = (QuestHeardKind.Line, 30), First = 1324, Then = 1324, Flags = [2449], Rules = RuleMode.Original }),
        new("Magnus", Main, 62115, 65641, 1046, 1869, 17) { Spirit = 16, Mark = 1021, Flags = [2462], Slides = (34, 33), ThanksLater = true },
        new("Magnus", Main, 62115, 65641, 1046, 1869, 17) { Spirit = 16, Again = 1, ReplyAgain = 2, Mark = 1021, Flags = [2462], Slides = (34, 33), ThanksLater = true, Rules = RuleMode.Original },
        Pattern(new("Gar", Main, 62025, 65646, 1605, 1837, 30) { Spirit = 20 }) with { Again = 21, ReplyAgain = 22 },
        Pattern(new("Dante", Main, 70134, 92108, 1013, 2461, 34) { Spirit = 20, Later = (QuestHeardKind.Window, 220) }),
        Pattern(new("Dante", Main, 70134, 92108, 1013, 2461, 34) { Spirit = 20, Leave = (QuestHeardKind.Window, 25), ThanksLater = true, Later = (QuestHeardKind.Line, 329), Rules = RuleMode.Original }),
        Pattern(new("Thorvald", Main, 20702, 55924, 1066, 2377, 34) { Spirit = 20, Mark = 1052, Quests = [1042], QuestsComeBack = true }),
        Pattern(new("Chukka", "bates mansion lev 2", 95, 82, 1166, 2395, 34) { Spirit = 20 }),
        Pattern(new("Torian Kel", "temple of the derian ka", 325, 368, 1661, 1844, 34) { Spirit = 20, Flags = [2559] }),
        Pattern(new("Torian Kel", "temple of the derian ka", 325, 368, 1661, 1844, 34) { Spirit = 20, Flags = [2559], ThanksOverAll = true, Rules = RuleMode.Original }),
        Pattern(new("Weldo Rubin", Main, 29872, 47351, 1077, 3083, 30) { Spirit = 20, Stage = Story, Alone = -1000, Quests = [1047] }) with { Again = 21, ReplyAgain = 22 },
        Pattern(new("The Bane of Kree", "void", 1176, 858, 1115, 2394, 34) { Spirit = 20, Mark = 2695, Flags = [2683, 2099], Slides = (5, 0), Counted = true }),
        Pattern(new("Arronax", "void - arronax's interior", 351, 331, 1116, 2393, 34) { Spirit = 20, Forced = true, Mark = 2043, Flags = [2091], Slides = (39, 0) }),
        new("Loghaire", "wheel clan", 480, 224, 1758, 1839, 17) { Spirit = 16, Mark = 2690, Flags = [1050, 2616], Slides = (31, 32) },
        new("Loghaire", "wheel clan", 480, 224, 1758, 1839, 17) { Mark = 2690, MarkComesOff = false, Flags = [1050, 2616], Slides = (31, 32), Rules = RuleMode.Original },
        new("Franklin Payne", Main, 70245, 92172, 1677, 1855, 17) { Spirit = 16, Stage = Story },
        new("Geoffrey Tarellond-Ashe", Main, 32343, 62443, 1358, 1858, 17) { Spirit = 16, Quests = [1075] },
        new("Raven", "qintarra", 1976, 2060, 1074, 1874, 17) { Spirit = 16, Stage = Story, Quests = [1046, 1019] },
        new("Raven", "qintarra", 1976, 2060, 1074, 1874, 17) { Again = 1, ReplyAgain = 2, Stage = Story, Quests = [1046, 1019], Rules = RuleMode.Original },
        new("Z'an Al'urin", "t'sen-ang", 2042, 1999, 1649, 1886, 17) { Spirit = 16 },
        new("Perriman Smythe", Main, 70245, 92172, 1646, 2265, 17) { Spirit = 16, Flags = [2209], Away = true },
        new("Tollo Underhill", "dernholm pits", 355, 303, 1647, 2275, 17) { Spirit = 16 },
        new("Waromon", Main, 75474, 20073, 1645, 2277, 17) { Spirit = 16, Flags = [2158] },
        new("Waromon", Main, 75474, 20073, 1645, 2277, 17) { Flags = [2158], NoOffer = true, Rules = RuleMode.Original },
        new("Sebastian", Main, 62257, 65649, 2834, 2835, 17) { Spirit = 16, Stage = world => world.Session.LearnRumor(world.Session.Version, 2139) },
        new("Kraka-tur", "void", 1190, 1052, 1114, 2871, 17) { Spirit = 16, Counted = true },
        new("Gorgoth", "void", 907, 850, 1113, 2872, 17) { Spirit = 16, Counted = true, Before = EndTheBeasts },
        new("Jayna Stiles", Main, 79148, 105635, 2886, 2887, 17) { Spirit = 16 },
        new("Jormund", "qintarra", 2039, 1991, 1381, 3095, 17) { Spirit = 16, Quests = [1081] },
        new("Vollinger", Main, 79104, 105626, 1650, 2273, 17) { Spirit = 16 }, // as installed his raise is refused and Sogg has no words: QuestScenarioNeverHeardRealDataTests
        new("Sogg Mead Mug", Main, 90239, 84191, 1644, 2271, 17) { Spirit = 16 },
        new("The dog", Main, 32233, 62469, 2911, 3091, 12) { Spirit = null, Again = 1, Reply = 5, ReplyAgain = 5, Joined = 20, Mark = 2368, MarkComesOff = false, Forced = true, ThanksLater = true },
    ];

    public static IEnumerable<object[]> Rows => Companions.Select((companion, row) => new object[] { row, companion.ToString() });

    [TestMethod, TestCategory("RealData")]
    [DynamicData(nameof(Rows))]
    public void A_companion_that_died_in_the_party_speaks_and_comes_back_as_its_scripts_have_it(int row, string name)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var of = Companions[row];
        using var world = QuestWorld.Open(root, of.Map, new CellCoord(of.X + 2, of.Y), premade: "human-male");
        world.UseRules(of.Rules);
        world.UseSpells();
        world.MakeCaster(50);
        foreach (var flag in of.Flags) world.SetFlag(flag, true);
        of.Stage?.Invoke(world);
        foreach (var quest in of.Quests) world.SetQuest(quest, SessionQuestState.Accepted);
        world.NpcsAct = false;
        world.StartAi();
        of.Before?.Invoke(world);
        // The third death of the Void's three is the one that counts for Kerghan's talk: two are dead already.
        if (of.Counted) { world.SetVariable(DeadOfTheVoid, 2); world.SetFlag(ThreeDeadFlag, false); }
        var npc = of.Away ? world.AddCompanion(of.Talk) : world.EntityOf(of.First ?? of.Talk);
        if (of.First is not null) Assert.IsTrue(world.Use.WriteObjectSlot(new ScrWriteback(ScrSource.Object, new(world.MapNumber, npc), ScrPoint.Dialog, new ScrSlot(of.Talk, 0, 0))), "the dialog the story gave it");
        FollowConsent? why = null;
        world.Session.RaisedFollowers.Bind(world.Ai.RaisedFacts, (who, reason) => { world.Ai.RaisedRefused(who, reason); if (who == npc) why = reason; });
        if (world.IsOff(npc)) { world.WakeUp(npc); world.WaitUntil(() => !world.IsOff(npc), 200); }
        Assert.IsFalse(world.IsOff(npc), "in play at this stage of the story");
        world.Frames(5);
        world.EndTalk();
        world.AgreeWith(npc);
        world.Befriend(npc);
        Assert.IsTrue(of.Away ? Led() : world.JoinWillingly(npc) is null, "it joins");
        Marks(dead: false, "alive");

        Die("in the party");
        var general = new QuestHeard(QuestHeardKind.Greeting);
        if (of.Spirit is { } line)
        {
            Assert.IsNull(world.CallSpirit(npc), "the spirit comes");
            var spirit = line == 0 ? general : Said(line);
            Assert.AreEqual(spirit, world.Ask(npc), "the spirit");
            Assert.AreEqual(spirit, world.Ask(npc), "the spirit, asked again");
        }
        else Assert.IsNotNull(world.CallSpirit(npc), "no spirit comes");

        Assert.IsNull(world.Raise(npc), "raised");
        Assert.IsTrue(Led(), "there is room: back in the party");
        Marks(dead: false, "raised");
        Thanks("back in the party");

        Die("again");
        var others = of.Alone is null ? world.FillParty(npc) : [];
        if (of.Alone is { } alignment) world.Session.ChangeHeroAlignment(world.Session.Version, alignment);
        Assert.IsNull(world.Raise(npc), "raised again");
        Assert.IsFalse(Led(), "it stays behind");
        Assert.AreEqual(of.Alone is null ? FollowConsent.LimitReached : FollowConsent.TooBad, why, "why it stays behind");
        Marks(dead: false, "behind");
        if (of.NoOffer) { Thanks("behind", follows: false); return; }
        Assert.AreEqual(Window(1), world.Ask(npc), "behind: the offer");
        if (!of.Forced)
        {
            Choose(of.Reply);
            Assert.IsFalse(Led(), "it may not join");
            Assert.AreEqual(1, world.Dialog.Open!.Options.Count, "the refusal has one reply");
            Choose(world.Dialog.Open!.Options[0].ResponseId.Value);
            Assert.AreEqual(of.Refused, world.Dialog.Open?.CurrentNode.Value, "after the refusal");
            Assert.AreEqual(Window(of.Again), world.Ask(npc), "behind: asked again");
            foreach (var other in others) world.SendAway(other);
            if (of.Alone is not null) world.AgreeWith(npc);
        }
        Choose(of.Forced ? of.Reply : of.ReplyAgain);
        Assert.IsTrue(Led(), "it takes the offer");
        Assert.AreEqual(of.Joined, world.Dialog.Open?.CurrentNode.Value, "after the join");
        Assert.AreEqual(1, world.Dialog.Open!.Options.Count, "the join has one reply");
        Assert.AreEqual(of.Leave.Kind == QuestHeardKind.Nothing ? default : new QuestHeard(of.Leave.Kind, of.After, of.Leave.Line), world.Answer(npc, world.Dialog.Open!.Options[0].ResponseId.Value), "after the join's reply");
        Marks(dead: false, "after the offer");
        if (of.ThanksLater) { Assert.AreEqual(of.After, Dialog(), "the dialog of the dead still"); Thanks("after the offer"); }
        else Own("after the offer");

        bool Led() => world.Session.QueryCompanion(npc).LedByPc;
        int Dialog() => world.Use.Slot(new(world.MapNumber, npc), ScrPoint.Dialog)?.Script ?? 0;
        QuestHeard Said(int number) => new(QuestHeardKind.Line, of.After, number);
        QuestHeard Window(int node) => new(QuestHeardKind.Window, of.After, node);
        void Choose(int reply) => Assert.IsTrue(world.Dialog.Choose(reply), $"reply {reply} of {string.Join(",", world.Dialog.Open?.Options.Select(option => option.ResponseId.Value) ?? [])}");

        void Die(string when)
        {
            Assert.IsTrue(world.Slay(npc, null), $"dead, {when}");
            Assert.AreEqual(of.After, Dialog(), $"the dialog of the dead, {when}");
            Marks(dead: true, when);
        }

        void Thanks(string when, bool follows = true)
        {
            var shown = world.Log.Events.Count;
            Assert.AreEqual(Said(of.Thanks), world.Ask(npc), $"the thanks, {when}");
            var over = world.Log.Events.Skip(shown).Count(logged => logged.Event.Kind == "said" && logged.Event.Detail == $"{of.After}:{of.Thanks}");
            Assert.IsTrue(of.ThanksOverAll ? over > 1 : over == 1, $"the thanks are read over {over}, {when}");
            Own(when, follows);
        }

        void Own(string when, bool follows = true)
        {
            Assert.AreEqual(of.Then ?? of.Talk, Dialog(), $"its own dialog again, {when}");
            Assert.AreEqual(follows, Led(), when);
            var next = world.Ask(npc);
            Assert.IsTrue(next.Kind is QuestHeardKind.Window or QuestHeardKind.Line && next.Script == (of.Then ?? of.Talk), $"the next talk is its own, {when}: {next}");
            if (when == "after the offer" && of.Later is { } later) Assert.AreEqual(new QuestHeard(later.Kind, of.Talk, later.Line), next, $"its own talk, {when}");
            world.EndTalk();
        }

        void Marks(bool dead, string when)
        {
            var died = dead || when != "alive";
            if (of.Mark is { } mark) Assert.AreEqual(dead || died && !of.MarkComesOff, world.Flag(mark), $"flag {mark}, {when}");
            if (of.Counted) Assert.AreEqual((dead, dead ? 3 : 2), (world.Flag(ThreeDeadFlag), world.Session.QueryGlobalVariable(DeadOfTheVoid)), $"the dead of the Void, {when}");
            foreach (var quest in of.Quests)
                Assert.AreEqual(dead || died && !of.QuestsComeBack, world.Session.QueryQuest(quest)?.Botched, $"quest {quest} failed, {when}");
            if (of.Slides is not { } slides) return;
            var shown = AreaSlideScripts.Run(AreaSlideKind.EndGame, world.Content, world.Session).Slides;
            var ofTheDead = dead || died && !of.MarkComesOff;
            foreach (var (slide, expected) in new[] { (slides.Living, !ofTheDead), (slides.Dead, ofTheDead) })
                if (slide != 0) Assert.AreEqual(expected, shown.Contains(slide), $"ending slide {slide}, {when}: {string.Join(",", shown)}");
        }
    }

    /// <summary>
    /// Virgil raised in the party fights before the first talk, and the game is saved and loaded before it. Under Steamwoven the thanks are still said and then he has the dialog of his present self; under Original the fight gives him that
    /// dialog at once. Who died under the Original rules (or in a save from before Steamwoven's repair) has the dead Virgil's first script whatever his self is, and gets the right dialog after the thanks too.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, RuleMode.Steamwoven, 0, 1849, 34, 1324)]
    [DataRow(RuleMode.Steamwoven, RuleMode.Steamwoven, 2444, 1841, 35, 1842)]
    [DataRow(RuleMode.Steamwoven, RuleMode.Steamwoven, 2449, 1847, 34, 1712)]
    [DataRow(RuleMode.Original, RuleMode.Steamwoven, 2449, 1849, 34, 1712)]
    [DataRow(RuleMode.Original, RuleMode.Original, 0, 1849, 0, 1324)]
    [DataRow(RuleMode.Original, RuleMode.Original, 2444, 1841, 0, 1842)]
    [DataRow(RuleMode.Original, RuleMode.Original, 2449, 1849, 0, 1712)]
    public void Virgils_thanks_outlast_a_fight_and_a_save_only_in_Steamwoven(RuleMode death, RuleMode talk, int flag, int after, int thanks, int then)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Main, new CellCoord(92961, 82594), premade: "human-male");
        world.UseRules(death);
        world.UseSpells();
        world.MakeCaster(50);
        if (flag != 0) world.SetFlag(flag, true);
        world.NpcsAct = false;
        world.StartAi();
        var npc = world.EntityOf(1324);
        world.Session.RaisedFollowers.Bind(world.Ai.RaisedFacts, world.Ai.RaisedRefused);
        world.Frames(5);
        world.EndTalk();
        world.AgreeWith(npc);
        world.Befriend(npc);
        Assert.IsNull(world.JoinWillingly(npc), "it joins");
        Assert.IsTrue(world.Slay(npc, null), "dead");
        Assert.AreEqual(after, Dialog(), "the dialog of the dead");
        world.UseRules(talk);
        Assert.IsNull(world.Raise(npc), "raised");
        Assert.IsTrue(world.Session.QueryCompanion(npc).LedByPc, "back in the party");

        world.Use.RunDangerPoint(ScrPoint.EnterCombat, npc, null, world.Session.Rules.Scripts);
        Assert.AreEqual(thanks == 0 ? then : after, Dialog(), "after the fight began");
        world.SaveAndLoad();
        Assert.AreEqual(thanks == 0 ? then : after, Dialog(), "loaded");
        if (thanks != 0) Assert.AreEqual(new QuestHeard(QuestHeardKind.Line, after, thanks), world.Ask(npc), "the thanks");
        Assert.AreEqual(then, Dialog(), "the dialog of his present self");
        Assert.AreEqual(then, world.Ask(npc).Script, "the next talk");
        world.EndTalk();
        world.Use.RunDangerPoint(ScrPoint.EnterCombat, npc, null, world.Session.Rules.Scripts);
        Assert.AreEqual(then, Dialog(), "a later fight");

        int Dialog() => world.Use.Slot(new(world.MapNumber, npc), ScrPoint.Dialog)?.Script ?? 0;
    }

    /// <summary>
    /// Vollinger raised in the party has a fight that begins before the first talk, and the game is saved and loaded: under Steamwoven the thanks are still said, then he has his own dialog. One who died under the Original rules (or in a save from
    /// before the repair) can be raised too.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void Vollingers_thanks_outlast_a_fight_and_a_save(RuleMode death)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Main, new CellCoord(79106, 105626), premade: "human-male");
        world.UseRules(death);
        world.UseSpells();
        world.MakeCaster(50);
        world.NpcsAct = false;
        world.StartAi();
        var npc = world.EntityOf(1650);
        world.Session.RaisedFollowers.Bind(world.Ai.RaisedFacts, world.Ai.RaisedRefused);
        world.Frames(5);
        world.AgreeWith(npc);
        world.Befriend(npc);
        Assert.IsNull(world.JoinWillingly(npc), "he joins");
        Assert.IsTrue(world.Slay(npc, null), "dead");
        if (death == RuleMode.Original)
        {
            StringAssert.Contains(world.Raise(npc), "Message:605", "as installed the raise is refused");
            world.SaveAndLoad();
            world.UseRules(RuleMode.Steamwoven);
            world.StartAi();
            world.Session.RaisedFollowers.Bind(world.Ai.RaisedFacts, world.Ai.RaisedRefused);
        }
        Assert.IsNull(world.Raise(npc), "raised");
        Assert.IsTrue(world.Session.QueryCompanion(npc).LedByPc, "back in the party");
        world.Use.RunCombatPassPoint(ScrPoint.StartCombat, npc, null, world.Session.Rules.Scripts);
        Assert.AreEqual(2273, Dialog(), "after the fight began");
        world.SaveAndLoad();
        Assert.AreEqual(new QuestHeard(QuestHeardKind.Line, 2273, 17), world.Ask(npc), "the thanks");
        Assert.AreEqual(1650, Dialog(), "his own dialog");
        world.Use.RunCombatPassPoint(ScrPoint.StartCombat, npc, null, world.Session.Rules.Scripts);
        Assert.AreEqual((1650, 1650), (Dialog(), world.Ask(npc).Script), "a later fight");

        int Dialog() => world.Use.Slot(new(world.MapNumber, npc), ScrPoint.Dialog)?.Script ?? 0;
    }

    // The beasts of the Void hunt the hero and his company from the first moment: the scene is held without them.
    private static void EndTheBeasts(QuestWorld world)
    {
        var gorgoth = world.EntityOf(1113);
        var at = world.CellOf(gorgoth)!.Value;
        // The two farthest live: they fill the party later.
        foreach (var npc in world.Ai.Scene.Npcs.Select(npc => npc.Entity).Where(npc => npc != gorgoth && !world.Session.QueryNpcDead(npc) && world.CellOf(npc) is not null)
            .OrderBy(npc => world.CellOf(npc) is { } cell ? Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y)) : 0).SkipLast(2).ToArray()) world.Session.Kill(world.Session.Version, world.LifeOf(npc));
    }
}
