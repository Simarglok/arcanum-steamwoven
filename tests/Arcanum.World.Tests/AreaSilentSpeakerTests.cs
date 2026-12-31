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

    public enum Falls { Dies, Faints, Fights, Flees }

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

        public void Dispose() => _talk.Dispose();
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
}
