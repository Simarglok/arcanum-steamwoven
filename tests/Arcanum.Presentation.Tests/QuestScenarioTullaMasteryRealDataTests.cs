using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenarios (<c>DAT_ROOT</c>, the game folder): the test for the mastery of a college in Tulla (issue 6942), from the talk with the master to the mastery and what it gives. The rows of the entries are
/// docs/research/ledger/ARC-SCRIPT-6942.md. Numbers only, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioTullaMasteryRealDataTests
{
    private const int Phantasm = 13, Divination = 1, Water = 5;

    private static TullaMastery? Open(ulong seed = 1)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return new(root, seed);
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    /// <summary>The whole way for each college, in the order of the colleges. A hero with four of the five spells is offered nothing in either rule mode and loses nothing; with the fifth it takes the test and becomes a master.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)] [DataRow(6)] [DataRow(7)]
    [DataRow(8)] [DataRow(9)] [DataRow(10)] [DataRow(11)] [DataRow(12)] [DataRow(13)] [DataRow(14)] [DataRow(15)]
    public void The_five_spells_the_test_and_the_mastery_of_a_college(int college)
    {
        using var t = Open(); if (t is null) return;
        t.Learn(college, 4);
        // The installed water master asked for the spells of Divination.
        if (college == Water) t.Learn(Divination, 5);
        // The doors of three tests need a strong caster (lock 50 and 100): more colleges.
        if (college is 2 or 6 or 7) for (var other = 0; other < 16 && t.Aptitude < 100; other++) if (other != college) t.Learn(other, 5);
        if (t.Aptitude < 30) t.Learn((college + 1) % 16, 1);
        Assert.IsTrue(t.Aptitude >= 30, $"the masters test the aptitude too: {t.Aptitude}");
        var untouched = t.State;
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
            for (var time = 0; time < 2; time++)
            {
                t.World.UseRules(mode);
                var lines = t.Ask(college, TullaMastery.Yes(college));
                Assert.IsFalse(lines.Intersect(TullaMastery.Offers(college)).Any(), $"{mode}: no offer in {string.Join(",", lines)}");
                Assert.AreEqual((false, untouched), (t.Medallion(college), t.State), $"{mode}");
            }
        t.Learn(college, 5);
        Assert.IsTrue(t.Ask(college, TullaMastery.Yes(college)) is var talk && talk.Intersect(TullaMastery.Offers(college)).Any(), $"the offer in {string.Join(",", talk)}");
        Assert.IsTrue(t.Medallion(college), "the medallion");
        Assert.IsFalse(t.WalkInPortal(), "the portal takes only a hero who wears it");
        t.Wear(college);
        t.PassTest(college);
        Assert.AreEqual(TullaMastery.StateOf(college, $"{college}", pending: false, done: true), t.State);
        // As installed the master offers the test again; the portal is closed.
        Assert.IsTrue(t.Ask(college, TullaMastery.Yes(college)) is var again && again.Intersect(TullaMastery.Offers(college)).Any(), $"asked again: {string.Join(",", again)}");
        Assert.IsFalse(t.WalkInPortal(), "the portal is closed");
        Assert.AreEqual(college, t.Mastered);
        // The numbers of the mastery: half the cost rounded up, half as many payments for the upkeep.
        t.World.UseSpells();
        var facts = new SpellTimeFacts(true, t.Mastered);
        for (var spell = college * 5; spell < college * 5 + 5; spell++)
        {
            var run = t.World.SpellRecords[spell].Run;
            Assert.AreEqual((run.Cost + 1) / 2, SpellCostRules.RunCost(run.Cost, spell, new(true, 0, t.Mastered), false), $"spell {spell}");
            Assert.AreEqual(2 * SpellRunRules.MaintainTime(run.MaintainPeriod, spell, facts with { MasteredCollege = SpellBookRules.NoMastery }), SpellRunRules.MaintainTime(run.MaintainPeriod, spell, facts), $"spell {spell}");
        }
    }

    /// <summary>A hero who has the medallion from an earlier talk and not the five spells comes to the end of the test: it is back in Tulla, nothing is marked, and after the fifth spell the same medallion gives the mastery, over a save too.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_medallion_without_the_five_spells_leaves_the_test_open(RuleMode mode)
    {
        using var t = Open(); if (t is null) return;
        t.World.UseRules(mode);
        t.TakeMedallionWithFourSpells(Phantasm);
        t.Wear(Phantasm);
        t.PassTest(Phantasm);
        Assert.AreEqual(TullaMastery.StateOf(SpellBookRules.NoMastery, "", pending: true, done: false), t.State);
        t.World.SaveAndLoad(); t.World.StartAi(); t.World.Frames(3); t.World.EndTalk();
        t.Learn(Phantasm, 5);
        t.PassTest(Phantasm);
        Assert.AreEqual(TullaMastery.StateOf(Phantasm, $"{Phantasm}", pending: false, done: true), t.State);
    }

    /// <summary>What a master pays: the hero casts a spell of its college that is kept up, before the mastery and after it; the masters give no second college.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_master_pays_half_and_half_as_often_and_no_second_college_is_given()
    {
        using var t = Open(); if (t is null) return;
        t.Learn(Phantasm, 5); t.Learn(Divination, 5);
        var spell = Records(t).Select((r, i) => (r, i)).First(r => r.i / 5 == Phantasm && r.r.Run.MaintainPeriod > 0 && r.r.Run.Cost % 2 == 1).i;
        var run = t.World.SpellRecords[spell].Run;
        var before = Payments(t, spell);
        t.Ask(Phantasm, TullaMastery.Yes(Phantasm)); t.Wear(Phantasm); t.PassTest(Phantasm);
        var after = Payments(t, spell);
        Assert.AreEqual((run.Cost, (run.Cost + 1) / 2), (before.Cost, after.Cost), "the cast");
        Assert.AreEqual(before.Upkeep, after.Upkeep, "one payment of the upkeep");
        Assert.AreEqual(2.0, (double)after.Ms / before.Ms, 0.02, "the time between two payments");
        // As installed another master gives its medallion, and it opens no portal.
        t.Ask(Divination, TullaMastery.Yes(Divination));
        Assert.IsTrue(t.Medallion(Divination), "the test is over, so another master offers its own");
        t.Session.Unequip(t.Session.Version, EquipmentSlot.Medallion, t.World.Inventory.InsertCheck, t.World.Inventory.ItemScripts(t.Session));
        t.Wear(Divination);
        Assert.IsFalse(t.WalkInPortal(), "the portal is closed for a master");
        Assert.AreEqual(GameSessionFailure.SpellBookRefused, t.Session.MasterHeroCollege(t.Session.Version, Divination).Failure);
        Assert.AreEqual(Phantasm, t.Mastered);
    }

    private static SessionSpellRecord[] Records(TullaMastery t) { t.World.UseSpells(); return t.World.SpellRecords; }

    /// <summary>The fatigue the cast costs, one payment of its upkeep and the time between two of them.</summary>
    private static (int Cost, int Upkeep, long Ms) Payments(TullaMastery t, int spell)
    {
        var world = t.World; world.UseSpells();
        t.Session.Heal(t.Session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        var paid = new List<(int Fatigue, long At)>(); var mark = world.SpellCaster.Log.Count;
        var cast = world.HeroCast(spell, SessionSpellCaster.Hero, SpellLocation.None, free: false);
        Assert.IsTrue(cast.Started, cast.Why);
        world.WaitUntil(() =>
        {
            foreach (var entry in world.SpellCaster.Log.Skip(mark)) if (entry.Kind == SpellCastEventKind.FatiguePaid) paid.Add((entry.Value, world.Session.QueryClockSnapshot().GameTimestampMs));
            mark = world.SpellCaster.Log.Count;
            return paid.Count >= 3;
        }, 40000);
        Assert.IsTrue(paid.Count >= 3, $"spell {spell}: {string.Join(" ", paid)} {cast} {string.Join(" ", world.SpellCaster.Log.TakeLast(5))}");
        world.SpellCaster.EndMaintainedSpells(SessionSpellCaster.Hero);
        world.Frames(5);
        return (paid[0].Fatigue, paid[2].Fatigue, paid[2].At - paid[1].At);
    }

    /// <summary>A companion goes through the portal with the hero and comes back with it; what it steps on marks nothing of the test.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_companion_takes_the_way_with_the_hero()
    {
        using var t = Open(); if (t is null) return;
        t.Learn(Phantasm, 5);
        t.Ask(Phantasm, TullaMastery.Yes(Phantasm)); t.Wear(Phantasm);
        // Not a master: each of them carries the medallion of its college.
        var masters = Enumerable.Range(0, 16).Select(c => t.World.EntityOf(1970 + c)).ToHashSet();
        var companion = t.World.Area.Snapshot.Objects.Where(o => o.Type == 16).Select(AreaConversationState.EntityId).First(id => !masters.Contains(id) && !t.Session.QueryNpcDead(id) && t.World.CellOf(id) is not null);
        Assert.IsTrue(t.World.Join(companion));
        var state = t.State;
        Assert.IsTrue(t.WalkInPortal());
        t.ThroughPortal();
        Assert.IsNotNull(t.World.CellOf(companion), "it stands on the test map");
        var end = t.EndTiles[0];
        t.World.Transfers!.EnterByCritter(new(end.X, end.Y), companion);
        Assert.AreEqual(state, t.State, "the companion on the end tile");
        foreach (var foe in t.World.Area.Snapshot.Objects.Where(o => o.Type == 16).Select(AreaConversationState.EntityId).Where(id => id != companion)) t.World.Slay(foe, null);
        t.World.Frames(5); t.World.EndTalk();
        t.Cross();
        t.ThroughPortal();
        Assert.AreEqual(TullaMastery.StateOf(Phantasm, $"{Phantasm}", pending: false, done: true), t.State);
        Assert.IsNotNull(t.World.CellOf(companion), "it is back in Tulla with the hero");
    }

    /// <summary>
    /// Original, as installed (issue 6961): with a test pending another master still gives its medallion, by the line of the unanswered offer. The end of the test counts both, and the mastery goes to the lower college, whichever medallion is worn.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void Two_medallions_before_the_test_give_the_mastery_of_the_lower_college()
    {
        using var t = Open(); if (t is null) return;
        t.World.UseRules(RuleMode.Original);
        t.Learn(Phantasm, 5); t.Learn(Divination, 5);
        t.Ask(Phantasm, TullaMastery.Yes(Phantasm));
        Assert.IsTrue(t.Medallion(Phantasm));
        // Asked again, the same master offers nothing.
        Assert.IsFalse(t.Ask(Phantasm, TullaMastery.Yes(Phantasm)).Intersect(TullaMastery.Offers(Phantasm)).Any());
        t.Ask(Divination, Unanswered);
        Assert.IsTrue(t.Medallion(Divination));
        t.Wear(Phantasm);
        t.PassTest(Phantasm);
        Assert.AreEqual(TullaMastery.StateOf(Divination, $"{Divination},{Phantasm}", pending: false, done: true), t.State);
    }

    /// <summary>The replies to the offer by the line of the unanswered one.</summary>
    private static readonly int[] Unanswered = [19, 38, 48, 96, 102, 107, 112];

    /// <summary>
    /// Steamwoven (issue 6961): another master offers nothing while a test is pending, asked before it or not, and the test gives the mastery of its own college. After the test that master offers its own again, as installed.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void A_second_master_offers_nothing_while_a_test_is_pending()
    {
        using var t = Open(); if (t is null) return;
        t.World.UseRules(RuleMode.Steamwoven);
        t.Learn(Phantasm, 5); t.Learn(Divination, 5);
        t.Ask(Phantasm, TullaMastery.Yes(Phantasm));
        Assert.IsTrue(t.Medallion(Phantasm));
        for (var time = 0; time < 2; time++)
        {
            var lines = t.Ask(Divination, Unanswered);
            Assert.IsTrue(lines.Length > 1 && !lines.Intersect([95, 101]).Any(), $"the talk goes on without the offer: {string.Join(",", lines)}");
            Assert.IsFalse(t.Medallion(Divination));
        }
        t.Wear(Phantasm);
        t.PassTest(Phantasm);
        Assert.AreEqual(TullaMastery.StateOf(Phantasm, $"{Phantasm}", pending: false, done: true), t.State);
        var after = t.Ask(Divination, Unanswered);
        Assert.IsTrue(after.Contains(95) && t.Medallion(Divination), $"offered as before: {string.Join(",", after)}");
    }

    /// <summary>
    /// A hero who lost the medallion of a pending test (issue 7001), for each college. Original: the master gives none, and the portal stays closed. Steamwoven: the same master gives one again, once, and the hero passes the test with it, over a save too.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(0)] [DataRow(1)] [DataRow(2)] [DataRow(3)] [DataRow(4)] [DataRow(5)] [DataRow(6)] [DataRow(7)]
    [DataRow(8)] [DataRow(9)] [DataRow(10)] [DataRow(11)] [DataRow(12)] [DataRow(13)] [DataRow(14)] [DataRow(15)]
    public void A_lost_medallion_is_given_again_by_the_master_of_the_test(int college)
    {
        using var t = Open(); if (t is null) return;
        t.LearnForTest(college);
        t.Ask(college, TullaMastery.Yes(college));
        var first = t.Medallions(college).Single();
        var (own, state) = (t.World.Inventory.AcquiredItemFields(t.Session, first)!, t.State);
        t.Lose(college);
        t.World.UseRules(RuleMode.Original);
        Assert.IsTrue(t.Ask(college, TullaMastery.NotYet(college)).Contains(TullaMastery.NotYetAnswer(college)), "the answer");
        Assert.IsFalse(t.Medallion(college), "Original: none");
        t.World.UseRules(RuleMode.Steamwoven);
        for (var time = 0; time < 2; time++)
        {
            Assert.IsTrue(t.Ask(college, TullaMastery.NotYet(college)).Contains(TullaMastery.NotYetAnswer(college)), "the answer");
            Assert.AreEqual((1, state), (t.Medallions(college).Length, t.State), $"one medallion, time {time}");
        }
        // It looks as the first one and is worth nothing to a merchant.
        var again = t.World.Inventory.AcquiredItemFields(t.Session, t.Medallions(college)[0])!;
        Assert.AreEqual((own.Object.Name, own.Object.Description, own.Object.CurrentArt, own.Item!.InventoryArt, own.Item.PaperDollArt, own.Item.UnknownDescription, own.Item.MagickTechComplexity, own.Item.Flags, own.Item.Weight),
            (again.Object.Name, again.Object.Description, again.Object.CurrentArt, again.Item!.InventoryArt, again.Item.PaperDollArt, again.Item.UnknownDescription, again.Item.MagickTechComplexity, again.Item.Flags, again.Item.Weight));
        Assert.AreEqual(0, again.Item.Worth);
        t.World.SaveAndLoad(); t.World.StartAi(); t.World.Frames(3); t.World.EndTalk();
        t.Wear(college);
        t.PassTest(college);
        Assert.AreEqual(TullaMastery.StateOf(college, $"{college}", pending: false, done: true), t.State);
    }

    /// <summary>Steamwoven (issue 7001): who has the medallion, on the body or with a follower, gets no second one, and no other master gives one.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_medallion_that_is_not_lost_is_not_given_again()
    {
        using var t = Open(); if (t is null) return;
        t.World.UseRules(RuleMode.Steamwoven);
        t.Learn(Phantasm, 5); t.Learn(Divination, 5);
        t.Ask(Phantasm, TullaMastery.Yes(Phantasm));
        var first = t.Medallions(Phantasm).Single();
        t.Wear(Phantasm);
        t.Ask(Phantasm, TullaMastery.NotYet(Phantasm));
        CollectionAssert.AreEqual(new[] { first }, t.Medallions(Phantasm), "worn");
        t.Session.Unequip(t.Session.Version, EquipmentSlot.Medallion, t.World.Inventory.InsertCheck, t.World.Inventory.ItemScripts(t.Session));
        var masters = Enumerable.Range(0, 16).Select(c => t.World.EntityOf(1970 + c)).ToHashSet();
        var companion = t.World.Area.Snapshot.Objects.Where(o => o.Type == 16).Select(AreaConversationState.EntityId).First(id => !masters.Contains(id) && !t.Session.QueryNpcDead(id) && t.World.CellOf(id) is not null);
        Assert.IsTrue(t.World.Join(companion));
        t.Hand(Phantasm, null, companion);
        t.Ask(Phantasm, TullaMastery.NotYet(Phantasm));
        Assert.IsFalse(t.Medallion(Phantasm), "with a follower");
        t.Hand(Phantasm, companion, null);
        t.Lose(Phantasm);
        t.Ask(Divination, TullaMastery.NotYet(Divination));
        Assert.IsFalse(t.Medallion(Phantasm) || t.Medallion(Divination), "another master");
        t.Ask(Phantasm, TullaMastery.NotYet(Phantasm));
        Assert.IsTrue(t.Medallion(Phantasm), "its own master");
    }

    /// <summary>Steamwoven (issue 7001): the first medallion, fetched from where it was left after the master gave another, is a second copy of the same college. The test gives one mastery and one reputation, and the copy opens no second test. It is left with
    /// somebody who is no follower, since the Tulla interior has no container: to the party both are a list of another holder.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_first_medallion_fetched_later_gives_no_second_mastery()
    {
        using var t = Open(); if (t is null) return;
        t.World.UseRules(RuleMode.Steamwoven);
        t.Learn(Phantasm, 5);
        t.Ask(Phantasm, TullaMastery.Yes(Phantasm));
        var masters = Enumerable.Range(0, 16).Select(c => t.World.EntityOf(1970 + c)).ToHashSet();
        var keeper = t.World.Area.Snapshot.Objects.Where(o => o.Type == 16).Select(AreaConversationState.EntityId).First(id => !masters.Contains(id) && !t.Session.QueryNpcDead(id) && t.World.CellOf(id) is not null);
        t.Hand(Phantasm, null, keeper);
        t.Ask(Phantasm, TullaMastery.NotYet(Phantasm));
        Assert.AreEqual(1, t.Medallions(Phantasm).Length);
        t.Hand(Phantasm, keeper, null);
        Assert.AreEqual(2, t.Medallions(Phantasm).Length);
        t.Wear(Phantasm);
        t.PassTest(Phantasm);
        var passed = TullaMastery.StateOf(Phantasm, $"{Phantasm}", pending: false, done: true);
        Assert.AreEqual(passed, t.State);
        Assert.AreEqual(1, t.Session.QueryReputations().Count(r => r.Reputation == 1026 + Phantasm));
        Assert.IsFalse(t.WalkInPortal(), "the portal is closed for the copy too");
        Assert.AreEqual(passed, t.State);
    }
}
