using System.Text;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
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
        Assert.IsFalse(talk.Effects.Any(e => e.Command.GetType().Name.Contains("Gold", StringComparison.Ordinal)), "no payment: the hero leads the companion, so no price screen");
        Assert.AreNotEqual(1000, talk.NpcLine?.Origin?.Number, "the price screen's quote line is not shown");
    }
}
