using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-193: the AREA conversation host's hostility port, the hostile check of the dialog start (ARC-AI-5477, ledger DR2) and of the reply step (ledger HR1–HR3). Synthetic content: the
/// invented SCR of <see cref="AreaReactionConversationTests"/> and an invented DLG whose one reply goes to a node.</summary>
[TestClass]
public sealed class AreaHostileConversationTests
{
    private const string Dialog = "{1}{Well?}{}{}{}{}{}" + "{2}{Go on.}{}{1}{}{3}{}" + "{3}{Argh.}{}{}{}{}{}";

    [TestMethod]
    public void A_speaker_the_host_calls_hostile_ends_the_talk_at_the_reply()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var asked = new List<string>();
        f.Host.NpcHostile = entity => { asked.Add(entity); return asked.Count > 1; };
        var talk = f.Host.Begin(f.Speaker).Conversation!;
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        CollectionAssert.AreEqual(new[] { f.Entity, f.Entity }, asked, "at the start and at the reply, on the speaker's entity");
        Assert.AreEqual(DialogEndKind.HostileRefusal, talk.End!.Kind);
        Assert.AreEqual("Well?", talk.NpcLine!.Text);
        Assert.AreEqual("[the NPC turned hostile and ended the dialog with its last line]", AreaConversationText.Outcome(talk));
        Assert.IsTrue(f.Host.EndReaction());
    }

    [TestMethod]
    public void A_speaker_hostile_at_the_start_ends_the_talk_before_its_first_line()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        f.Host.NpcHostile = _ => true;
        var start = f.Host.Begin(f.Speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        var talk = start.Conversation!;
        Assert.AreEqual(DialogEndKind.HostileRefusal, talk.End!.Kind);
        Assert.IsTrue(AreaConversationText.EndsWithNpcLine(talk), "a floating line, no window");
        Assert.AreNotEqual("Well?", talk.NpcLine?.Text);
        Assert.AreEqual(0, talk.Options.Count);
        Assert.IsTrue(f.Host.EndReaction(), "the reaction conversation opened before the check");
    }

    [TestMethod]
    public void A_calm_speaker_and_a_host_without_the_check_let_the_reply_go_on()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var plain = f.Host.Begin(f.Speaker).Conversation!;
        plain.Select(plain.Options[0].Token);
        Assert.AreEqual("Argh.", plain.NpcLine!.Text, "no AI host: the check is not made");
        Assert.IsTrue(f.Host.EndReaction());

        f.Host.NpcHostile = _ => false;
        var calm = f.Host.Begin(f.Speaker).Conversation!;
        calm.Select(calm.Options[0].Token);
        Assert.AreEqual("Argh.", calm.NpcLine!.Text);
        Assert.IsTrue(f.Host.EndReaction());
    }

    [TestMethod]
    public void The_check_is_not_made_while_the_viewer_has_no_ai_host_and_a_rebound_host_keeps_it()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var asked = 0;
        var available = false;
        Func<string, bool> sink = _ => ++asked > 1;
        f.Host.NpcHostile = sink;
        f.Host.HeroAttackAvailable = () => available;
        var without = f.Host.Begin(f.Speaker).Conversation!;
        without.Select(without.Options[0].Token);
        Assert.AreEqual(0, asked);
        Assert.AreEqual("Argh.", without.NpcLine!.Text);
        Assert.IsTrue(f.Host.EndReaction());
        available = true;
        var with = f.Host.Begin(f.Speaker).Conversation!;
        with.Select(with.Options[0].Token);
        Assert.AreEqual(2, asked);
        Assert.IsTrue(f.Host.EndReaction());
        Assert.AreSame(sink, f.Host.Rebind(f.Session).NpcHostile);
    }

    /// <summary>ARC-SCRIPT-1598 (0x567460 after the dialog action's earlier actions): a dialog start the callback refuses opens no conversation and starts no reaction record; a callback that accepts changes nothing.</summary>
    [TestMethod]
    public void A_dialog_start_the_callback_refuses_opens_no_conversation()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(Dialog);
        var asked = new List<string>();
        var refused = f.Host.Begin(f.Speaker, startRefused: speaker => { asked.Add(AreaConversationState.EntityId(speaker.Row)); return true; });
        Assert.AreEqual(AreaConversationStartStatus.DialogStartRefused, refused.Status, refused.Detail);
        Assert.IsNull(refused.Conversation);
        CollectionAssert.AreEqual(new[] { f.Entity }, asked, "asked once, for the speaker");
        Assert.IsFalse(f.Host.EndReaction(), "no reaction conversation was opened");
        var accepted = f.Host.Begin(f.Speaker, startRefused: _ => false);
        Assert.AreEqual(AreaConversationStartStatus.Started, accepted.Status, accepted.Detail);
        Assert.IsNotNull(accepted.Conversation);
        Assert.IsTrue(f.Host.EndReaction());
    }

    // 0x567460 (ledger ST4, DSH2): a start that ends on the NPC's last line returns before the uncovering of both sides; an opened talk uncovers both. The first node's action string has run by then.
    [TestMethod]
    [DataRow(true, false, true, DisplayName = "the hostile answer")]
    [DataRow(false, true, true, DisplayName = "a greeting that ends the talk")]
    [DataRow(false, false, false, DisplayName = "the talk opens")]
    public void A_start_that_ends_at_once_uncovers_nobody_and_an_opened_talk_uncovers_both_sides(bool hostile, bool greetingEnds, bool hidden)
    {
        const string follower = "oid:follower";
        using var f = AreaReactionConversationTests.Fixture.Create(greetingEnds ? "{1}{g:9 fl 2}{}{}{}{}{}" + "{2}{Go away.}{}{}{}{}{}" : Dialog, npc: true, hero: true);
        var session = f.Session;
        if (greetingEnds) f.Host.GreetingTexts = new AreaGreetingTexts(AreaGreetingTextsStatus.Ready, GeneratedDialogFiles.Create(new MesFile?[GeneratedDialogFiles.Count]), new MesFile?[4], "synthetic");
        // A greeting reads the NPC's stored stats: the invented NPC of the AI host's tests lends its fields, the speaker keeps its own script slots.
        using var stats = AreaAiHostRebindTests.Open();
        var speaker = f.Speaker with { Row = f.Speaker.Row with { EffectiveFields = [.. stats.RowB.EffectiveFields.Where(field => field.Slot != 31), .. f.Speaker.Row.EffectiveFields.Where(field => field.Slot == 31)] } };
        // The speaker is hidden because it follows the hidden hero; the hostile answer is forced.
        foreach (var npc in new[] { f.Entity, follower })
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, npc).Disposition, npc);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ToggleHeroConcealment(session.Version).Disposition);
        SessionCombatant[] all = [SessionCombatant.Hero, SessionCombatant.Critter(f.Entity), SessionCombatant.Critter(follower)];
        Assert.IsTrue(all.All(session.IsConcealed), "setup: everybody is hidden");
        var told = new List<string>();
        session.ConcealmentNotice = calls => told.AddRange(calls.Select(call => call.Entity));
        var hiddenWhenAsked = false;
        f.Host.NpcHostile = _ => { hiddenWhenAsked = all.All(session.IsConcealed); return hostile; };

        var start = f.Host.Begin(speaker);

        Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
        Assert.IsTrue(hiddenWhenAsked, "the hostile answer is asked while everybody is still hidden");
        Assert.AreEqual(hidden, AreaConversationText.EndsWithNpcLine(start.Conversation!), $"{start.Conversation!.Phase} {start.Conversation.End?.Kind} {start.Conversation.Frontier?.Kind} {start.Conversation.Failure?.Kind}");
        CollectionAssert.AreEqual(all.Select(_ => hidden).ToArray(), all.Select(session.IsConcealed).ToArray());
        Assert.AreEqual(hidden ? 0 : 3, told.Count, "a level-5 interrupt goes with each uncovering: " + string.Join(",", told));
        Assert.IsTrue(f.Host.EndReaction());
        CollectionAssert.AreEqual(all.Select(_ => hidden).ToArray(), all.Select(session.IsConcealed).ToArray(), "the end of the talk changes nothing");
    }
}
