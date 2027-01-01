using Arcanum.Data.Objects;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The reply step's can-speak test (0x413130 asks 0x4AD800, ledger R6888-3) through the conversation host, the shared <see cref="AreaCanSpeak"/> and the dialog flow: the speaker's state changes while the talk is open. The scene is
/// <see cref="AreaAiFollowerTests"/>' (a free NPC and a companion); the SCR and the DLG are invented.
/// </summary>
[TestClass]
public sealed class AreaSilentSpeakerTests
{
    private const string Dialog = "{1}{Well?}{}{}{}{}{}" + "{2}{Go on.}{}{1}{}{3}{RP 1001}" + "{3}{Thanks.}{}{}{}{}{}" + "{4}{Bye.}{}{1}{}{0}{}";

    public enum Falls { Dies, Faints, Fights, Flees, SwitchedOff }

    private sealed class Rig : IDisposable
    {
        private readonly AreaReactionConversationTests.Fixture _talk;

        public Rig(RuleMode mode, bool companion, bool deathSpeech = false)
        {
            var scene = AreaAiFollowerTests.OpenTalkScene(mode);
            (Session, Ai, Combat) = (scene.Session, scene.Host, scene.Combat);
            var (entity, key) = companion ? scene.Companion : scene.Free;
            _talk = AreaReactionConversationTests.Fixture.Create(Dialog, npc: true, hero: true, deathSpeech: deathSpeech, shared: Session, key: key, inventory: scene.Inventory);
            Assert.AreEqual(entity, _talk.Entity);
            CanSpeak = new(() => Session, () => Combat, () => Ai, speaker => Session.QueryNpcDead(AreaConversationState.EntityId(speaker.Row)));
            Host.SpeakerCanSpeak = speaker => CanSpeak.DialogStart(speaker) == CanSpeakRules.Free;
            Live = new() { Host = Host, CanSpeak = CanSpeak };
            Flow = new(Live);
        }

        public GameSessionOwner Session { get; }
        public AreaAiHost Ai { get; }
        public AreaCombatHost Combat { get; }
        public AreaCanSpeak CanSpeak { get; }
        public AreaDialogFlowTests.Live Live { get; }
        public AreaDialogFlow Flow { get; }
        public AreaConversationHost Host => _talk.Host;
        public AreaSpeaker Speaker => _talk.Speaker;
        public string Npc => _talk.Entity;

        public DialogConversation Open()
        {
            Flow.BeginConversation(Speaker, replaceWindows: true);
            return Live.Opened?.Conversation ?? throw new AssertFailedException($"no talk: {Live.LastNotice}");
        }

        public void Let(Falls falls)
        {
            var target = Combat.Build(Session, Npc).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
            switch (falls)
            {
                case Falls.Dies: Assert.AreEqual(GameSessionDisposition.Changed, Session.Kill(Session.Version, target).Disposition); break;
                case Falls.Faints:
                    Assert.AreEqual(GameSessionDisposition.Changed, Session.ApplyDamage(Session.Version, target, new LifeDamage { Fatigue = 500 }).Disposition);
                    Assert.IsTrue(Session.QueryLife(target).View!.Status is { IsUnconscious: true, IsDead: false });
                    break;
                case Falls.SwitchedOff:
                    // What a script's toggle state (56) of an NPC the map data stores on leaves in the session.
                    Assert.AreEqual(GameSessionDisposition.Changed, Session.SetMapChange(Session.Version, new(Live.Map), MapChangeKey.ForEntity(Npc, AreaUseScriptHost.OffProperty), 1).Disposition);
                    break;
                default:
                    Session.SetDangerState(Session.Version, new SessionDangerRequest
                    {
                        Entity = Npc, State = falls == Falls.Fights ? DangerState.CombatFocus : DangerState.Flee, Target = SessionCombatant.Hero,
                        Reaction = new(new(60, Arcanum.Simulation.Character.CharacterRace.Human, false, false), new(Arcanum.Simulation.Character.CharacterRace.HalfElf, 0, 0, [], [], [], false), 30),
                    });
                    Assert.AreEqual(falls == Falls.Fights ? DangerState.CombatFocus : DangerState.Flee, Session.QueryDanger(Npc).State);
                    break;
            }
        }

        // What every destroyer of a placed NPC leaves in the session.
        public void Destroy()
        {
            Assert.AreEqual(GameSessionDisposition.Changed, Session.SetMapChange(Session.Version, new(Live.Map), MapChangeKey.ForEntity(Npc, AreaUseScriptHost.DestroyedProperty), 1).Disposition);
            Assert.IsTrue(CanSpeak.Destroyed(Speaker));
        }

        // The window is open, as the viewer and the quest kit hold it.
        public DialogConversation OpenWindow()
        {
            var talk = Open();
            Live.Open = true;
            Assert.IsNotNull(Host.ReactionOpen);
            return talk;
        }

        public void AssertEndedWithoutAScript()
        {
            Assert.IsFalse(Live.Open, "the window is closed");
            Assert.IsNull(Flow.Speaker);
            Assert.IsNull(Flow.VoiceStart);
            Assert.IsNull(Host.ReactionOpen, "the reaction conversation is closed");
            CollectionAssert.DoesNotContain(Live.Reports, "resumed", "only a picked reply resumes the script");
        }

        public void Dispose() => _talk.Dispose();
    }

    // Destroying an NPC ends the hero's talk with it at once (0x43CCA0 to 0x5678D0), and no script point runs.
    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_talk_ends_with_its_destroyed_speaker_and_no_script_runs(RuleMode mode, bool companion)
    {
        using var rig = new Rig(mode, companion);
        rig.OpenWindow();
        rig.Flow.OpenHeartbeatConversation();
        Assert.IsTrue(rig.Live.Open, "the speaker is there: the talk stays");
        rig.Destroy();
        rig.Flow.OpenHeartbeatConversation();
        rig.AssertEndedWithoutAScript();
        CollectionAssert.AreEqual(new[] { "dialog-open", "dialog-gone" }, rig.Live.Reports);
        rig.Flow.OpenHeartbeatConversation();
        Assert.AreEqual(2, rig.Live.Reports.Count, "it ends once");
    }

    // A created critter leaves no record of its destroy: the session holds it no longer.
    [TestMethod]
    public void A_talk_ends_with_its_destroyed_created_critter()
    {
        using var rig = new Rig(RuleMode.Original, companion: false);
        rig.OpenWindow();
        var made = rig.Session.CreateObject(rig.Session.Version, SessionCreatedKind.Critter, 28359, new(1), new(12, 21)).Object!.Entity;
        rig.Flow.Speaker = rig.Speaker with { Row = rig.Speaker.Row with { Key = rig.Speaker.Row.Key with { ObjectIdSha256 = CreatedObjectRows.KeyId(made) } } };
        rig.Flow.OpenHeartbeatConversation();
        Assert.IsTrue(rig.Live.Open, "it is there: the talk stays");
        Assert.AreEqual(GameSessionDisposition.Changed, rig.Session.DestroyCreatedObject(rig.Session.Version, made).Disposition);
        rig.Flow.OpenHeartbeatConversation();
        rig.AssertEndedWithoutAScript();
    }

    [TestMethod]
    public void A_reply_picked_before_the_talk_of_the_destroyed_speaker_is_closed_resumes_no_script()
    {
        using var rig = new Rig(RuleMode.Original, companion: false);
        var talk = rig.OpenWindow();
        rig.Destroy();
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        Assert.IsTrue(talk.Unheard);
        rig.Flow.EndConversation(talk, resume: true);
        rig.AssertEndedWithoutAScript();
        Assert.IsFalse(rig.Session.HeroHasReputation(1001));
    }

    // 0x43D0E0 (the off flag) and a death call no dialog end: the talk stays open to the next reply.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_speaker_that_died_or_was_switched_off_keeps_the_talk_open(bool switchedOff)
    {
        using var rig = new Rig(RuleMode.Original, companion: false);
        rig.OpenWindow();
        rig.Let(switchedOff ? Falls.SwitchedOff : Falls.Dies);
        rig.Flow.OpenHeartbeatConversation();
        Assert.IsTrue(rig.Live.Open);
        Assert.IsNotNull(rig.Flow.Speaker);
    }

    // The talk of the destroyed NPC is over in the call that destroyed it, so a talk another script asks for next is not refused by it.
    [TestMethod]
    public void A_talk_asked_after_the_destroy_opens_in_place_of_the_ended_one()
    {
        using var rig = new Rig(RuleMode.Original, companion: false);
        rig.OpenWindow();
        rig.Destroy();
        var talk = new ScrDialogStart(new ScrObjectRef(rig.Live.Map, AreaScriptHost.PcCode), new ScrObjectRef(rig.Live.Map, "npc:another"), 7, 0, 0);
        rig.Flow.AskTalk(talk);
        Assert.AreEqual(talk, rig.Flow.HeartbeatDialog);
        rig.Flow.OpenHeartbeatConversation();
        rig.AssertEndedWithoutAScript();
        Assert.IsTrue(rig.Flow.TakeAskedOpened(), "the asked talk was taken to its opening, not dropped");
    }

    [TestMethod]
    [DataRow(Falls.Dies, RuleMode.Original)]
    [DataRow(Falls.Dies, RuleMode.Steamwoven)]
    [DataRow(Falls.Dies, RuleMode.Original, true)]
    [DataRow(Falls.Dies, RuleMode.Steamwoven, true)]
    [DataRow(Falls.Faints, RuleMode.Original)]
    [DataRow(Falls.Faints, RuleMode.Steamwoven)]
    [DataRow(Falls.Fights, RuleMode.Original)]
    [DataRow(Falls.Fights, RuleMode.Steamwoven)]
    [DataRow(Falls.Flees, RuleMode.Original)]
    [DataRow(Falls.Flees, RuleMode.Steamwoven)]
    [DataRow(Falls.SwitchedOff, RuleMode.Original)]
    [DataRow(Falls.SwitchedOff, RuleMode.Steamwoven)]
    public void A_reply_to_a_speaker_that_fell_silent_runs_nothing_and_its_script_goes_on(Falls falls, RuleMode mode, bool deathSpeech = false)
    {
        using var rig = new Rig(mode, companion: false, deathSpeech);
        var talk = rig.Open();
        rig.Let(falls);
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(1)), talk.End);
        Assert.AreEqual("Well?", talk.NpcLine!.Text);
        Assert.AreEqual(0, talk.Effects.Count);
        Assert.IsFalse(rig.Session.HeroHasReputation(1001), "the reply's action did not run");
        Assert.IsFalse(AreaConversationText.EndsWithNpcLine(talk), "no line is floated at the close");

        rig.Flow.EndConversation(talk, resume: true);
        CollectionAssert.AreEqual(new[] { "dialog-open", "resumed" }, rig.Live.Reports, "the end's tail runs once");
        // The interpreter (0x4449B0, SU15) runs the dialog point of a dead NPC only for a script with the death-speech flag, whoever asks.
        StringAssert.Contains(rig.Live.LastNotice, falls == Falls.Dies && !deathSpeech ? nameof(ScrStop.DeadWithoutSpeech) : nameof(AreaConversationStartStatus.ScriptEnded), "line 1 of the script returns");
        Assert.IsNull(rig.Host.ReactionOpen);
        Assert.IsNull(rig.Flow.Speaker);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a free NPC")]
    [DataRow(true, DisplayName = "a companion")]
    public void A_speaker_that_can_speak_answers_as_before(bool companion)
    {
        using var rig = new Rig(RuleMode.Steamwoven, companion);
        var talk = rig.Open();
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual("Thanks.", talk.NpcLine!.Text);
        Assert.IsTrue(rig.Session.HeroHasReputation(1001));
    }

    [TestMethod]
    public void A_companion_that_faints_answers_no_more()
    {
        using var rig = new Rig(RuleMode.Steamwoven, companion: true);
        var talk = rig.Open();
        rig.Let(Falls.Faints);
        talk.Select(talk.Options[0].Token);
        Assert.AreEqual(DialogEndKind.ReturnToScript, talk.End!.Kind);
        Assert.IsFalse(rig.Session.HeroHasReputation(1001));
    }

    [TestMethod]
    public void A_rebound_host_keeps_the_test_and_a_host_without_it_asks_nothing()
    {
        using var rig = new Rig(RuleMode.Steamwoven, companion: false);
        var test = rig.Host.SpeakerCanSpeak;
        Assert.AreSame(test, rig.Host.Rebind(rig.Session).SpeakerCanSpeak);
        rig.Host.SpeakerCanSpeak = null;
        var talk = rig.Open();
        rig.Let(Falls.Dies);
        talk.Select(talk.Options[0].Token);
        Assert.AreEqual("Thanks.", talk.NpcLine!.Text);
    }

    // A guard whose heartbeat switched him off at nightfall while the hero walked up (installed script 1669): the dialog action's start is refused (0x567460 asks 0x4AD800), and a talk a script asks for is as well.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void No_talk_opens_with_a_speaker_that_was_switched_off_before(RuleMode mode)
    {
        using var rig = new Rig(mode, companion: false);
        rig.Let(Falls.SwitchedOff);
        rig.Flow.BeginConversation(rig.Speaker, replaceWindows: true);
        Assert.IsNull(rig.Live.Opened);
        CollectionAssert.AreEqual(new[] { "dialog-none" }, rig.Live.Reports);
        rig.Flow.AskTalk(Asked(rig));
        Assert.IsNull(rig.Flow.HeartbeatDialog, "the asked talk is not accepted");
        rig.Flow.OpenHeartbeatConversation();
        Assert.IsNull(rig.Live.Opened);
    }

    // The original opens an asked talk in the script's call; the off flag after it closes nothing, and the next reply is refused.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_talk_asked_before_the_switch_opens_and_its_first_reply_is_refused(RuleMode mode)
    {
        using var rig = new Rig(mode, companion: false);
        rig.Flow.AskTalk(Asked(rig));
        Assert.IsNotNull(rig.Flow.HeartbeatDialog);
        rig.Let(Falls.SwitchedOff);
        rig.Flow.OpenHeartbeatConversation();
        var talk = rig.Live.Opened?.Conversation;
        Assert.IsNotNull(talk, rig.Live.LastNotice);
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        Assert.IsFalse(rig.Session.HeroHasReputation(1001));
    }

    private static ScrDialogStart Asked(Rig rig) => new(new ScrObjectRef(rig.Live.Map, AreaScriptHost.PcCode), new ScrObjectRef(rig.Live.Map, rig.Npc), rig.Speaker.ScriptId, 0, 1);
}
