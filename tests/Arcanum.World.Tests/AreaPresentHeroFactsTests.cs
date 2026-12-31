using Arcanum.Data.Characters;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The conversation host asks the session's hero anew, so the replies follow an intelligence that changed on the shown map, between two talks and within one. Invented dialog and script (ARC-SCRIPT-6927).</summary>
[TestClass]
public sealed class AreaPresentHeroFactsTests
{
    private const string Dialog = "{1}{Hello.}{}{}{}{}{}{2}{Dull.}{}{-4}{}{10}{}{3}{Plain.}{}{5}{}{10}{}{4}{Twelve.}{}{12}{}{10}{}"
        + "{10}{Well?}{}{}{}{}{}{11}{Dull.}{}{-4}{}{0}{}{12}{Plain.}{}{5}{}{0}{}{13}{Twelve.}{}{12}{}{0}{}";

    private static void Change(GameSessionOwner session, int by) => Assert.AreEqual(GameSessionDisposition.Changed, session.AddHeroEffect(session.Version,
        new SessionEffectDefinition(160 + by, [new(EffectAttributeKind.Stat, (int)CharacterStat.Intelligence, EffectChangeOperator.Add, by)]), EffectCause.Spell).Disposition);

    private static string Offered(DialogConversation talk) => string.Join("|", talk.Options.Select(option => option.Text).Where(text => text.Length > 0));

    private static DialogConversation Begin(AreaReactionConversationTests.Fixture f)
    {
        var start = f.Host.Begin(f.Speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        return start.Conversation!;
    }

    [TestMethod]
    public void A_talk_opened_after_the_change_offers_the_replies_of_the_new_intelligence_both_ways()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog, hero: true);
        void Talks(int intelligence, string expected)
        {
            Assert.AreEqual(intelligence, f.Host.Profile.Pc.Intelligence);
            Assert.AreEqual(expected, Offered(Begin(f)), $"intelligence {intelligence}");
            Assert.IsTrue(f.Host.EndReaction());
        }
        Talks(8, "Plain.");
        Change(f.Session, 4);
        Talks(12, "Plain.|Twelve.");
        Change(f.Session, -7);
        Talks(5, "Plain.");
        Change(f.Session, -1);
        Talks(4, "Dull.");
        Change(f.Session, 1);
        Talks(5, "Plain.");
    }

    [TestMethod]
    public void A_change_within_a_talk_counts_from_its_next_node()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog, hero: true);
        var talk = Begin(f);
        Change(f.Session, -4);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options.Single(option => option.Text == "Plain.").Token).Status);
        Assert.AreEqual("Dull.", Offered(talk));
    }

    [TestMethod]
    public void Without_a_hero_the_given_facts_stay()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        Assert.AreEqual(AreaConversationProfile.Diagnostic.Pc, f.Host.Pc);
        Assert.AreEqual("Plain.", Offered(Begin(f)));
    }
}
