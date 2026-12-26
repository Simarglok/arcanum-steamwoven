using Arcanum.Data.Scripts;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4036 (ledger IV107–IV109; 0x4B0980 cases 22 and 23, 0x465530): the hero's auto-level scheme and its sheet clicks rewield the hero after each magick or tech point write. Over the synthetic
// hero and wield scripts of the TraitIdx tests: the scaled wield-on adds charms by the aptitude, 714 prints a line (wield off and on: two lines a rewield).
public sealed partial class SessionSpellCasterTraitIndexTests
{
    private const int PrintingScript = 714;

    private static List<(string[] Lines, int Magick, int Tech, int Rank, int Degree, int Repair, int Unspent)> Watch(GameSessionOwner owner, NpcScriptHost host)
    {
        var seen = new List<(string[], int, int, int, int, int, int)>();
        owner.StandingItemScripts = () => host;
        host.Printed = () =>
        {
            var hero = owner.QueryHero()!;
            seen.Add(([], hero.Stats[8], hero.Stats[9], hero.Advancement.Colleges.Sum(), hero.Advancement.TechDegrees[0], SkillRules.Points(hero.Advancement.TechSkills[0]), hero.UnspentPoints));
        };
        return seen;
    }

    [TestMethod]
    public void A_spell_click_rewields_the_hero_over_the_magick_points_before_the_rank_and_the_payment()
    {
        var (owner, _, host) = WornHero(PrintingScript, PrintingScript);
        using var o = owner;
        var seen = Watch(owner, host);
        var lines = new List<string>();
        owner.ItemRunOutput = (messages, _) => lines.AddRange(messages.Select(message => message.Text));
        var before = owner.QueryHero()!;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.OpenHeroEditor().Disposition);
        var bought = owner.SpendHeroPoint(owner.Version, AdvancementTrack.College, 0);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (bought.Disposition, bought.Failure));
        Assert.AreEqual(owner.Version, bought.Version);
        Assert.AreEqual(2, seen.Count, "wield off and wield on");
        // The setter stores the magick points before the rank and the unspent points move last.
        Assert.IsTrue(seen.All(s => (s.Magick, s.Rank, s.Unspent) == (before.Stats[8] + 1, 0, before.UnspentPoints)));
        CollectionAssert.AreEqual(new[] { "line", "line" }, lines);
        Assert.AreEqual((before.Stats[8] + 1, 1), (owner.QueryHero()!.Stats[8], owner.QueryHero()!.Advancement.Colleges[0]));
        Assert.IsTrue(owner.QueryHero()!.UnspentPoints < before.UnspentPoints);

        seen.Clear();
        var after = owner.QueryHero()!;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RefundHeroPoint(owner.Version, AdvancementTrack.College, 0).Disposition);
        Assert.AreEqual(2, seen.Count);
        Assert.IsTrue(seen.All(s => (s.Magick, s.Rank, s.Unspent) == (before.Stats[8], 1, after.UnspentPoints)));
        Assert.AreEqual((before.Stats[8], 0, before.UnspentPoints), (owner.QueryHero()!.Stats[8], owner.QueryHero()!.Advancement.Colleges[0], owner.QueryHero()!.UnspentPoints));
    }

    [TestMethod]
    public void A_degree_and_a_tech_skill_click_rewield_the_hero_over_the_tech_points_they_wrote()
    {
        var (owner, _, host) = WornHero(PrintingScript, PrintingScript);
        using var o = owner;
        var seen = Watch(owner, host);
        var before = owner.QueryHero()!;
        owner.OpenHeroEditor();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendHeroPoint(owner.Version, AdvancementTrack.TechDiscipline, 0).Disposition);
        var raised = owner.QueryHero()!;
        Assert.IsTrue(raised.Stats[9] > before.Stats[9]);
        // The degree is written after the setter.
        Assert.AreEqual(2, seen.Count);
        Assert.IsTrue(seen.All(s => (s.Tech, s.Degree, s.Unspent) == (raised.Stats[9], 0, before.UnspentPoints)));

        seen.Clear();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendHeroPoint(owner.Version, AdvancementTrack.TechSkill, 0).Disposition);
        var skilled = owner.QueryHero()!;
        // The tech skill setter writes the skill before the tech points.
        Assert.AreEqual(2, seen.Count);
        Assert.IsTrue(seen.All(s => (s.Tech, s.Repair, s.Unspent) == (skilled.Stats[9], 1, raised.UnspentPoints)));

        seen.Clear();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RefundHeroPoint(owner.Version, AdvancementTrack.TechSkill, 0).Disposition);
        Assert.AreEqual(2, seen.Count);
        Assert.IsTrue(seen.All(s => (s.Tech, s.Repair, s.Unspent) == (raised.Stats[9], 0, skilled.UnspentPoints)));

        seen.Clear();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RefundHeroPoint(owner.Version, AdvancementTrack.TechDiscipline, 0).Disposition);
        Assert.AreEqual(2, seen.Count);
        Assert.IsTrue(seen.All(s => (s.Tech, s.Degree) == (before.Stats[9], 1)));
    }

    [TestMethod]
    public void The_charms_of_the_scaled_wield_on_follow_a_sheet_click()
    {
        var (owner, _, host) = WornHero();
        using var o = owner;
        owner.StandingItemScripts = () => host;
        var equipped = HeroCharms(owner);
        owner.OpenHeroEditor();
        for (var college = 0; college < 4; college++)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendHeroPoint(owner.Version, AdvancementTrack.College, college).Disposition);
            Assert.AreEqual(HeroExpectedCharms(owner), HeroCharms(owner));
        }
        Assert.AreNotEqual(equipped, HeroCharms(owner), "the clicks moved the aptitude");
    }

    [TestMethod]
    public void A_click_that_writes_no_point_or_is_refused_rewields_nothing()
    {
        var (owner, _, host) = WornHero(PrintingScript, PrintingScript);
        using var o = owner;
        var seen = Watch(owner, host);
        owner.OpenHeroEditor();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendHeroPoint(owner.Version, AdvancementTrack.BasicSkill, 1).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendHeroPoint(owner.Version, AdvancementTrack.Fatigue, 0).Disposition);
        // At the editor's floor.
        Assert.AreEqual(GameSessionDisposition.Rejected, owner.RefundHeroPoint(owner.Version, AdvancementTrack.TechDiscipline, 0).Disposition);
        Assert.AreEqual(0, seen.Count);
    }

    [TestMethod]
    public void Without_a_script_host_the_click_stands_and_the_rewield_is_reported()
    {
        var (owner, _, _) = WornHero(PrintingScript, PrintingScript);
        using var o = owner;
        var refused = new List<GameSessionFailure>();
        owner.HeroRewieldRefused = refused.Add;
        owner.OpenHeroEditor();
        var bought = owner.SpendHeroPoint(owner.Version, AdvancementTrack.College, 0);
        Assert.AreEqual((GameSessionDisposition.Changed, 1), (bought.Disposition, owner.QueryHero()!.Advancement.Colleges[0]));
        CollectionAssert.AreEqual(new[] { GameSessionFailure.ItemScriptUnsupported }, refused);
        // A host that throws at the report changes nothing: the next click stands too.
        using var watch = new HostErrorWatch();
        owner.HeroRewieldRefused = _ => throw new ArgumentException("a host's fault");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RefundHeroPoint(owner.Version, AdvancementTrack.College, 0).Disposition);
        Assert.AreEqual(0, owner.QueryHero()!.Advancement.Colleges[0]);
        CollectionAssert.AreEqual(new[] { "HeroRewieldRefused in RefuseHeroRewield" }, watch.Places);
    }

    private static (GameSessionOwner Owner, NpcScriptHost Host) SchemedHero(string scheme)
    {
        var rules = SessionAutoLevelRules.Create(new Dictionary<int, AutoLevelScheme> { [61] = AutoLevelRules.Parse(System.Text.Encoding.ASCII.GetBytes(scheme)).Scheme! },
            AutoLevelRules.DefaultSpellWillpower)!;
        var hero = SkilledHero([8, 10, 8, 8, 8, 8, 8, 8, 5, 2]);
        var made = GameSessionOwner.Create(Descriptor() with { Hero = hero, Experience = ExperienceStateTests.SmallQuestRules(), AutoLevel = rules });
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        var owner = made.Owner!;
        // Set after creation: the creation's run of a scheme would spend the starting points.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetAutoLevelScheme(owner.Version, SessionSchemeTarget.Hero, 61).Disposition);
        var host = new NpcScriptHost();
        host.Slots[("kit:1", SessionScriptPoint.WieldOn)] = PrintingScript;
        host.Slots[("kit:1", SessionScriptPoint.WieldOff)] = PrintingScript;
        Accepts(owner.Equip(owner.Version, "kit:1", EquipmentSlot.Weapon, EquipmentStateTests.Wearable(1, EquipmentStateTests.Blade with { MagickTechComplexity = 40 }, [SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff]),
            EquipmentStateTests.Drawn, _ => SessionInsertVerdict.Accepted, host));
        return (owner, host);
    }

    [TestMethod]
    public void The_heros_scheme_rewields_after_each_point_write_of_an_experience_award()
    {
        var (owner, host) = SchemedHero("fire 2, gun_smithy 1");
        using var o = owner;
        var seen = Watch(owner, host);
        var award = owner.AwardHeroExperience(owner.Version, 30000);
        Assert.AreEqual(GameSessionDisposition.Changed, award.Disposition);
        Assert.AreEqual(owner.Version, award.Version);
        var writes = award.Award!.Purchases!.Count(p => p.Track is AdvancementTrack.College or AdvancementTrack.TechDiscipline or AdvancementTrack.TechSkill);
        Assert.IsTrue(writes >= 3);
        Assert.AreEqual(2 * writes, seen.Count, "one rewield a write");
        // The first write is the first spell's: its magick points, not yet its rank.
        Assert.AreEqual((6, 0), (seen[0].Magick, seen[0].Rank));
        Assert.AreEqual((7, 1), (seen[2].Magick, seen[2].Rank));
        Assert.AreEqual(2, owner.QueryHero()!.Advancement.Colleges.Sum());
    }

    [TestMethod]
    public void The_heros_scheme_rewields_after_a_quest_completion_and_a_stat_write_of_experience()
    {
        var (owner, host) = SchemedHero("fire 2");
        using var o = owner;
        var seen = Watch(owner, host);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WriteHeroExperienceStat(owner.Version, 30000).Result.Disposition);
        Assert.AreEqual(4, seen.Count);

        var (other, otherHost) = SchemedHero("fire 2");
        using var p = other;
        var otherSeen = Watch(other, otherHost);
        Assert.AreEqual(GameSessionDisposition.Changed, other.AwardQuestExperience(other.Version, 5).Disposition);
        Assert.AreEqual(4, otherSeen.Count);
    }

    [TestMethod]
    public void A_quest_the_hero_completes_rewields_it_after_the_schemes_point_writes()
    {
        var (owner, host) = SchemedHero("fire 2");
        using var o = owner;
        var seen = Watch(owner, host);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetQuestState(owner.Version, 1003, SessionQuestState.Completed, out var award).Disposition);
        Assert.AreEqual((1, 4), (award!.LevelsGained, seen.Count));
    }

    [TestMethod]
    public void The_award_of_an_item_events_script_rewields_the_hero_when_the_host_takes_it()
    {
        const int AwardOnWieldOff = 721;
        var (owner, host) = SchemedHero("fire 2");
        using var o = owner;
        host.Programs[AwardOnWieldOff] = WieldEventScriptTests.Program(WieldEventScriptTests.Do(
            WieldEventScriptTests.C(ScrCatalogue.Action.GiveQuestExperience, (WieldEventScriptTests.Triggerer, 0), WieldEventScriptTests.N(5))));
        var ring = new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring } };
        host.Slots[("kit:2", SessionScriptPoint.WieldOff)] = AwardOnWieldOff;
        Accepts(owner.Equip(owner.Version, "kit:2", EquipmentSlot.Ring1, EquipmentStateTests.Wearable(2, ring, [SessionScriptPoint.WieldOff]), EquipmentStateTests.Drawn, _ => SessionInsertVerdict.Accepted, host));
        var seen = Watch(owner, host);
        Accepts(owner.Unequip(owner.Version, EquipmentSlot.Ring1, _ => SessionInsertVerdict.Accepted, host));
        Assert.AreEqual((2, 0, true), (owner.QueryHero()!.Level, seen.Count, owner.HasUnappliedItemRunEffects), "the award landed with the move; nothing rewielded yet");
        Assert.AreEqual(1, owner.TakeItemScriptAwards().Count);
        Assert.AreEqual((4, false), (seen.Count, owner.HasUnappliedItemRunEffects), "wield off and wield on of the worn weapon after each of the two spells");
    }
}
