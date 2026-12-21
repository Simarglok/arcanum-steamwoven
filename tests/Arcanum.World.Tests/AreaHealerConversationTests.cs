using System.Text;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-1732: the AREA conversation host's healer seam (the <c>h:</c> reply). Synthetic content: the invented SCR of
/// <see cref="AreaReactionConversationTests"/> and an invented DLG whose one reply is the healer marker. The menu itself is the dialog runtime's
/// (<c>DialogHealerTests</c>) and the speaker's facts and effects are the AI host's (<c>AreaAiSkillTests</c>).</summary>
[TestClass]
public sealed class AreaHealerConversationTests
{
    private const string Dialog = "{1}{Well?}{}{}{}{}{}" + "{2}{h:}{}{1}{}{3}{}" + "{3}{Done.}{}{}{}{}{}";

    [TestMethod]
    public void The_h_reply_stays_blocked_without_an_ai_host_or_the_modules_texts_and_the_seams_survive_a_rebind()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var talk = f.Host.Begin(f.Speaker).Conversation!;
        Assert.AreEqual((DialogOptionBlockKind.UnsupportedInteraction, DialogOptionTransition.Unsupported), (talk.Options[0].Block!.Kind, talk.Options[0].Transition), "no AI host, no skill texts");
        Assert.IsTrue(f.Host.EndReaction());

        Func<AreaAiHost?> none = () => null;
        Func<int, string?> names = spell => $"Spell{spell}";
        f.Host.HealerHost = none;
        f.Host.SpellName = names;
        var asked = f.Host.Begin(f.Speaker).Conversation!;
        Assert.IsNotNull(asked.Options[0].Block, "an AI host that answers none does not admit the reply either");
        Assert.IsTrue(f.Host.EndReaction());
        var rebound = f.Host.Rebind(f.Session);
        Assert.AreSame(none, rebound.HealerHost);
        Assert.AreSame(names, rebound.SpellName);
    }

    // ARC-SCRIPT-2008 (ledger HLR7, HLR8, HLR11; parent ARC-SCRIPT-1996): the talk's speaker is a companion the AI host runs through its follower list, so the
    // healer port reads it there. Synthetic: the AI host of AreaAiFollowerTests (a healer companion of the hero, spell book rank 1, the invented healing
    // spell) and a skill.mes of two names; the generated dialog files are empty, so the menu is read by its transitions.
    [TestMethod]
    public void A_companion_speaker_the_ai_host_runs_offers_the_h_reply_and_a_spell_pick_ends_with_no_price_screen()
    {
        var (session, ai, companion, key, inventory) = AreaAiFollowerTests.OpenHealerScene();
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog, npc: true, hero: true, shared: session, key: key, inventory: inventory);
        Assert.AreEqual(companion, f.Entity, "the speaker is the AI host's companion");
        var skills = MesFile.Parse(Encoding.Latin1.GetBytes("{10}{Heal}{11}{Pick}"));
        Assert.AreEqual(MesParseStatus.Parsed, skills.Status);
        f.Host.GreetingTexts = new AreaGreetingTexts(AreaGreetingTextsStatus.Ready, GeneratedDialogFiles.Create(new MesFile?[GeneratedDialogFiles.Count]), new MesFile?[4],
            "synthetic", SkillTexts.Create(skills.File!));
        f.Host.HealerHost = () => ai;
        f.Host.SpellName = spell => $"Spell{spell}";

        var talk = f.Host.Begin(f.Speaker).Conversation!;
        var reply = talk.Options[0];
        Assert.IsNull(reply.Block, "the h: reply is offered for the follower speaker");
        Assert.AreEqual(DialogOptionTransition.Healer, reply.Transition);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(reply.Token).Status);
        // The skill service, the first submenu (rank 1) and the way out.
        CollectionAssert.AreEqual(new[] { DialogOptionTransition.HealerStep, DialogOptionTransition.HealerStep, DialogOptionTransition.Direct }, talk.Options.Select(o => o.Transition).ToArray());
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[1].Token).Status);
        CollectionAssert.AreEqual(new[] { DialogOptionTransition.HealerStep, DialogOptionTransition.Direct }, talk.Options.Select(o => o.Transition).ToArray(), "the spell 60 and the way out");
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[0].Token).Status);
        Assert.IsTrue(talk.Effects.Any(e => e.Command is HealerSpellCommand { Free: false } c && c.Spell == AreaHealerCastTests.Spell), "the cast is the companion's own, at the normal cost");
        Assert.IsNotNull(ai.RunOf(companion), "the AI host started the cast of the companion");
        Assert.AreEqual(1, talk.Effects.Count(e => e.Command is HealerSpellCommand), "one cast");
        // A price screen would still offer [HealerStep (yes), Direct (no)]; the done screen offers the way out only.
        CollectionAssert.AreEqual(new[] { DialogOptionTransition.Direct }, talk.Options.Select(o => o.Transition).ToArray(), "no price screen after the pick");
    }
}

/// <summary>ARC-WORLD-5233 (0x4AD950 and 0x4AA7A0, ledger NLD8 and NLD3): the dialog's own follow and wait facts of a speaker read the mind-control record through the AI host.</summary>
[TestClass]
public sealed class AreaConversationMindControlTests
{
    private const int MindControlled = 0x8000000;

    private static (AreaReactionConversationTests.Fixture F, AreaAiHost Ai, AreaAiHost? Unused) Open(bool controlled, bool wire)
    {
        var (session, ai, _, key, inventory) = AreaAiFollowerTests.OpenHealerScene();
        var f = AreaReactionConversationTests.Fixture.Create(null, npc: true, hero: true, shared: session, key: key, inventory: inventory, companions: _ => AreaCompanionRoster.Virgil);
        if (controlled)
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, f.Entity, SessionObjectFlagField.Spell, MindControlled, true, dataHas: false).Disposition);
        if (wire) f.Host.HealerHost = () => ai;
        return (f, ai, null);
    }

    [TestMethod]
    public void A_mind_controlled_speaker_the_hero_leads_is_accepted_by_the_follow_check()
    {
        var (f, _, _) = Open(controlled: true, wire: true);
        using (f)
        {
            Assert.IsTrue(f.Host.ConsentFactsOf(f.Speaker)!.MindControlledByPc, "the chain from the speaker reaches the hero");
            Assert.IsFalse(f.Host.ConsentFactsOf(f.Speaker)!.MindControllerFound, "no controller record");
        }
    }

    [TestMethod]
    public void A_speaker_that_is_not_mind_controlled_or_a_host_without_the_ai_host_keeps_the_bits_clear()
    {
        var (f, _, _) = Open(controlled: false, wire: true);
        using (f) Assert.IsFalse(f.Host.ConsentFactsOf(f.Speaker)!.MindControlledByPc);
        var (g, _, _) = Open(controlled: true, wire: false);
        using (g) Assert.IsFalse(g.Host.ConsentFactsOf(g.Speaker)!.MindControlledByPc, "without the AI host the roster's fixed false stays");
    }

    [TestMethod]
    public void The_wait_timer_is_scheduled_only_without_the_control_at_an_eligible_index_under_the_hero_and_under_an_unreadable_npc_leader()
    {
        static long? Timer(PartyWaitFacts w) => Arcanum.Simulation.Party.CompanionLoyaltyRules.WaitTimerMs(w.WaitIndex, w.LeaderPersuasion, w.LeaderCharisma, w.MindControlled);
        var eligible = AreaCompanionRoster.Virgil with { WaitIndex = 1 };
        foreach (var npcLeader in new[] { false, true })
        {
            var (free, _, _) = Open(controlled: false, wire: true);
            using (free)
            {
                if (npcLeader) Assert.AreNotEqual(GameSessionDisposition.Rejected, free.Session.ForceJoinLeader(free.Session.Version, free.Entity, "oid:npc:unreadable-leader").Disposition);
                Assert.IsNotNull(Timer(free.Host.WaitFactsOf(eligible, free.Entity)), $"the baseline schedules a timer (npc leader {npcLeader})");
            }
            var (held, _, _) = Open(controlled: true, wire: true);
            using (held)
            {
                if (npcLeader) Assert.AreNotEqual(GameSessionDisposition.Rejected, held.Session.ForceJoinLeader(held.Session.Version, held.Entity, "oid:npc:unreadable-leader").Disposition);
                Assert.IsNull(Timer(held.Host.WaitFactsOf(eligible, held.Entity)), $"a mind-controlled speaker gets no timer (npc leader {npcLeader})");
            }
        }
    }

    [TestMethod]
    public void The_follow_check_refuses_a_speaker_without_the_control_and_accepts_the_hero_controlled_one()
    {
        static FollowConsent Check(PartyConsentFacts c) => FollowConsentRules.Evaluate(new(c.MindControlledByPc, c.PcPersuasion, c.PcCharisma, c.PcAlignment, c.PcLevel, null, false,
            -1500, c.Thresholds, c.NpcAlignment, c.NpcLevel, 0, 0, true));
        var (free, _, _) = Open(controlled: false, wire: true);
        using (free) Assert.AreNotEqual(FollowConsent.Accepted, Check(free.Host.ConsentFactsOf(free.Speaker)!), "the baseline refuses at reaction -1500");
        var (held, _, _) = Open(controlled: true, wire: true);
        using (held) Assert.AreEqual(FollowConsent.Accepted, Check(held.Host.ConsentFactsOf(held.Speaker)!));
    }
    [TestMethod]
    public void A_hero_controller_record_is_found_and_accepted_by_the_dialog_check_where_the_baseline_refuses()
    {
        static FollowConsent Check(PartyConsentFacts c) => FollowConsentRules.Evaluate(new(c.MindControlledByPc, c.PcPersuasion, c.PcCharisma, c.PcAlignment, c.PcLevel, null, false,
            -1500, c.Thresholds, c.NpcAlignment, c.NpcLevel, 0, 0, true));
        var (f, host, caster, record) = AreaAiHeroLedMindControlTests.Open();
        using (f)
        {
            AreaAiHeroLedMindControlTests.Lead(f, f.B, SessionSpellCaster.Hero);
            using var talk = AreaReactionConversationTests.Fixture.Create(null, npc: true, hero: true, shared: f.Session, key: f.RowB.Key, companions: _ => AreaCompanionRoster.Virgil);
            talk.Host.HealerHost = () => host;
            Assert.AreEqual(f.B, talk.Entity, "the speaker is the AI host's NPC");
            var baseline = talk.Host.ConsentFactsOf(talk.Speaker)!;
            Assert.IsFalse(baseline.MindControllerFound);
            Assert.AreNotEqual(FollowConsent.Accepted, Check(baseline), "the baseline refuses at reaction -1500");
            AreaAiHeroLedMindControlTests.Cast(f, caster, record, SessionSpellCaster.Hero, f.B, hero: true);
            var held = talk.Host.ConsentFactsOf(talk.Speaker)!;
            Assert.IsTrue(held.MindControllerFound, "the controller record is the hero's cast");
            Assert.AreEqual(FollowConsent.Accepted, Check(held));
            Assert.IsTrue(talk.Host.WaitFactsOf(talk.Host.FactsOf(talk.Speaker)!, talk.Entity).MindControlled);
        }
    }

    [TestMethod]
    public void The_wait_timer_of_a_mind_controlled_speaker_is_not_scheduled()
    {
        var (f, _, _) = Open(controlled: true, wire: true);
        using (f)
        {
            var facts = f.Host.FactsOf(f.Speaker)!;
            Assert.IsTrue(f.Host.WaitFactsOf(facts, f.Entity).MindControlled);
        }
        var (g, _, _) = Open(controlled: false, wire: true);
        using (g) Assert.IsFalse(g.Host.WaitFactsOf(g.Host.FactsOf(g.Speaker)!, g.Entity).MindControlled);
    }
}
