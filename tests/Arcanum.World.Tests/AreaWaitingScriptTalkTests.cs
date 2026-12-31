using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// A talk a script asks for while the NPC cannot speak. Its tests are asked at the script's own moment, as the original's (0x447282 calls 0x567460), so a run the NPC gets later in the same pump does not refuse
/// it; a refused talk is lost under the Original rules and waits under Steamwoven until the blow and the focus are over. Invented map and NPC, no original data.
/// </summary>
[TestClass]
public sealed class AreaWaitingScriptTalkTests
{
    private sealed class Scene : IDisposable
    {
        private readonly AreaAiHostRebindTests.Fixture _fixture = AreaAiHostRebindTests.Open();
        private long _now = 1_000;

        public Scene(RuleMode mode, ScriptContent? content = null, bool foe = false)
        {
            Assert.AreNotEqual(GameSessionDisposition.Rejected, Session.SelectRules(mode));
            Ai = _fixture.Build(_fixture.Scene(0, AreaAiHostRebindTests.Sector(0, 0), foe ? [AreaAiHostRebindTests.NpcA(_fixture), new AreaAiNpc(Foe, _fixture.RowB, new CellCoord(63, 10))] : [AreaAiHostRebindTests.NpcA(_fixture)]));
            Ai.Frame(_now);
            var speaker = new AreaSpeaker(0, _fixture.RowA, 7, _fixture.RowA.WorldX!.Value, _fixture.RowA.WorldY!.Value);
            var plan = new AreaSourcePlan(5000, AreaAiHostRebindTests.Map, new AreaSectorCoordinate(0, 0), 0, "maps/waiting-talk", [new AreaInputIdentity(new AreaInputKey(AreaSourceRole.Module), 1, new string('a', 64))], []);
            var snapshot = new AreaSnapshot(new object(), 1, plan, [], [], [_fixture.RowA], [], new AreaReconciliation(1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), []);
            var host = new AreaConversationHost(snapshot, [speaker], content, Session);
            Live = new() { Host = host, Map = AreaAiHostRebindTests.Map, CanSpeak = new(() => Session, () => _fixture.Combat, () => Ai, s => Session.QueryNpcDead(AreaConversationState.EntityId(s.Row))) };
            Flow = new(Live);
        }

        public GameSessionOwner Session => _fixture.Session;
        public AreaObjectRecord Row => _fixture.RowA;
        public string Npc => _fixture.A;
        public string Foe => _fixture.B;
        public AreaAiHost Ai { get; }
        public AreaDialogFlowTests.Live Live { get; }
        public AreaDialogFlow Flow { get; }
        public bool Opened => Live.OpenedFor is not null;

        public void Ask() => Flow.AskTalk(new ScrDialogStart(new(AreaAiHostRebindTests.Map, AreaScriptHost.PcCode), new(AreaAiHostRebindTests.Map, Npc), 7, 2, 5));

        /// <summary>The frame's end: the clock goes on and the flow opens what may open.</summary>
        public void Frame(long ms = 50) { Ai.Frame(_now += ms); Flow.OpenHeartbeatConversation(); }

        public void Blow()
        {
            Ai.PerformAttack(Npc, AiSchedulerRules.Pc);
            Assert.IsNotNull(Ai.RunOf(Npc), "the attack gave the NPC a run: " + Ai.TraceOf(Npc)?.Perform);
        }

        public void EndBlow()
        {
            Session.InterruptGoals(Npc, GoalInterruptRules.MaxLevel);
            Assert.IsNull(Ai.RunOf(Npc));
        }

        /// <summary>The hero enters combat mode with turns and ends the own one; the NPC has the next.</summary>
        public void Round()
        {
            var world = new AreaCombatWorld(1, () => [new(SessionCombatant.Hero, new CellCoord(58, 12), 0, null), new(SessionCombatant.Critter(Npc), new CellCoord(62, 10), 0, null)],
                _ => new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() });
            var turns = new SessionCombatModeContext { TurnBased = true, World = world };
            Live.Gate = (Session, turns, () => new() { Threats = Ai.CombatThreats() });
            Assert.AreEqual(GameSessionDisposition.Changed, Session.SetCombatMode(Session.Version, SessionCombatant.Hero, true, turns).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, Session.EndCombatTurn(Session.Version, SessionCombatant.Hero, world).Disposition);
            Assert.AreEqual(SessionCombatant.Critter(Npc), Session.QueryCombatRound()?.Actor);
        }

        public void Danger(DangerState state, string? who = null)
        {
            var set = Session.SetDangerState(Session.Version, new SessionDangerRequest
            {
                Entity = who ?? Npc, State = state, Target = state == DangerState.None ? null : SessionCombatant.Hero,
                Reaction = new(new(60, CharacterRace.Human, false, false), new(CharacterRace.HalfElf, 0, 0, [], [], [], false), 30),
            });
            Assert.AreEqual(GameSessionDisposition.Changed, set.Disposition, set.Failure.ToString());
        }

        public void Kill(SessionLifeTarget target) => Assert.AreEqual(GameSessionDisposition.Changed, Session.Kill(Session.Version, target).Disposition);

        public void Dispose() => _fixture.Dispose();
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_free_npc_is_asked_at_the_scripts_moment_and_a_run_it_gets_after_does_not_refuse_the_talk(RuleMode mode)
    {
        using var s = new Scene(mode);
        s.Ask();
        Assert.AreEqual(s.Npc, s.Flow.AcceptedPartner, "the hero's partner from the script's call on");
        s.Blow();
        s.Frame();
        Assert.IsTrue(s.Opened);
        Assert.IsNull(s.Flow.AcceptedPartner, "the open window holds the speaker from here on");
        Assert.AreEqual(0, s.Flow.Waiting.Count);
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_deferred_calls_and_a_used_objects_talk_is_tested_as_the_script_asks(RuleMode mode, bool used)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-6734-");
        try
        {
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            Directory.CreateDirectory(Path.Combine(root.FullName, "scr"));
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat());
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            File.WriteAllBytes(Path.Combine(root.FullName, "scr", "00794talk.scr"), TalkScript());
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var s = new Scene(mode, content);
            if (used)
            {
                // The used object is the NPC itself, so a script of one line asks for its talk (an installed door's finds its guard first).
                var row = s.Row with { EffectiveFields = [.. s.Row.EffectiveFields.Where(f => f.Slot != 31), new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Use, [0, 0, 794])], null)] };
                var host = new AreaUseScriptHost(s.Session, AreaAiHostRebindTests.Map, [row], [], content, AreaScriptEmptyWorld.World);
                new AreaScriptHooks(new AreaScriptHooksCombatTests.Live(s.Session, host, row) { Flow = s.Flow }).DoorUseStops(row, host.Pc, hero: true);
            }
            else
            {
                var map = new SessionMapId(AreaAiHostRebindTests.Map);
                var world = new AreaEventWorld(() => null, () => s.Live.Host, callDialog: talk => s.Flow.AskTalk(talk));
                Assert.IsTrue(world.RunScriptCall(new(794, 0, new(map, SessionEventKinds.PlayerEntity), new(map, s.Npc))), world.LastCallRefusal);
            }
            Assert.AreEqual(s.Npc, s.Flow.AcceptedPartner, "tested inside the run");
            s.Blow();
            s.Danger(DangerState.CombatFocus);
            s.Frame();
            Assert.IsTrue(s.Opened, "neither the run nor the focus that came after refuses it");
            Assert.IsTrue(s.Flow.TakeAskedOpened());
            Assert.IsFalse(s.Flow.TakeAskedOpened(), "told once");
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void A_companion_named_by_another_map_is_tested_and_held_as_the_shown_maps()
    {
        using var s = new Scene(RuleMode.Original);
        s.Flow.AskTalk(new ScrDialogStart(new(AreaAiHostRebindTests.Map, AreaScriptHost.PcCode), new(AreaAiHostRebindTests.Map + 1, s.Npc), 7, 2, 5));
        Assert.AreEqual(s.Npc, s.Flow.AcceptedPartner);
        s.Blow();
        s.Frame();
        Assert.IsTrue(s.Opened, "not dropped as a talk of another map");
    }

    // One line: dialog at node 1, then skip default.
    private static byte[] TalkScript()
    {
        var bytes = new byte[64 + 2 * 132];
        void Int(int at, int value) => System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at), value);
        Int(52, 2); Int(56, 2);
        Int(64 + 44, ScrCatalogue.Action.Dialog);
        bytes[64 + 48] = (byte)ScrValueKind.Number; Int(64 + 56, 1);
        Int(64 + 132 + 44, ScrCatalogue.Action.ReturnSkipDefault);
        return bytes;
    }

    [TestMethod]
    public void A_talk_asked_in_the_middle_of_a_blow_opens_when_the_blow_is_over()
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Blow();
        s.Ask();
        Assert.IsNull(s.Flow.AcceptedPartner, "a waiting talk holds nobody: the NPC goes on fighting");
        for (var frame = 0; frame < 5; frame++) s.Frame();
        Assert.IsFalse(s.Opened);
        Assert.IsNotNull(s.Ai.RunOf(s.Npc), "the blow is not cut short");
        s.EndBlow();
        s.Frame();
        Assert.IsTrue(s.Opened);
        CollectionAssert.AreEqual(new[] { "dialog-waits", "dialog-open" }, s.Live.Reports);
        s.Live.OpenedFor = null;
        s.Frame();
        Assert.IsFalse(s.Opened, "once");
    }

    [TestMethod]
    public void A_talk_asked_of_an_npc_with_its_combat_focus_opens_when_the_focus_is_gone()
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Danger(DangerState.CombatFocus);
        s.Ask();
        s.Frame();
        Assert.IsFalse(s.Opened);
        s.Danger(DangerState.None);
        s.Frame();
        Assert.IsTrue(s.Opened);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "in the middle of a blow")]
    [DataRow(false, DisplayName = "with its combat focus")]
    public void Under_the_original_rules_the_refused_talk_is_lost(bool blow)
    {
        using var s = new Scene(RuleMode.Original);
        if (blow) s.Blow(); else s.Danger(DangerState.CombatFocus);
        s.Ask();
        if (blow) s.EndBlow(); else s.Danger(DangerState.None);
        s.Frame();
        Assert.IsFalse(s.Opened);
        Assert.AreEqual(0, s.Flow.Waiting.Count);
        CollectionAssert.AreEqual(new[] { "dialog-none" }, s.Live.Reports);
    }

    [TestMethod]
    public void A_talk_that_waited_too_long_is_dropped()
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Blow();
        s.Ask();
        s.Frame(AreaWaitingTalks.LimitMs);
        Assert.AreEqual(1, s.Flow.Waiting.Count, "at the limit it still waits");
        s.Frame(1);
        Assert.AreEqual(0, s.Flow.Waiting.Count);
        s.EndBlow();
        s.Frame();
        Assert.IsFalse(s.Opened);
    }

    [TestMethod]
    [DataRow("fight")]
    [DataRow("conversation")]
    [DataRow("panel")]
    public void Time_in_which_no_talk_could_open_does_not_make_it_older(string held)
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Blow();
        s.Ask();
        s.EndBlow();
        void Hold(bool on) { if (held == "fight") s.Live.Held = on; else if (held == "conversation") s.Live.Open = on; else s.Live.Blocked = on; }
        Hold(true);
        s.Frame(10 * AreaWaitingTalks.LimitMs);
        Assert.IsFalse(s.Opened);
        Hold(false);
        s.Frame();
        Assert.IsTrue(s.Opened);
    }

    [TestMethod]
    [DataRow("npc dead", 0)]
    [DataRow("hero dead", 0)]
    [DataRow("hero unconscious", 1)]
    [DataRow("gate", 1)]
    public void An_accepted_talk_is_refused_by_what_the_rest_of_the_pump_changed(string change, int waits)
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Ask();
        Assert.IsNotNull(s.Flow.AcceptedPartner);
        if (change == "npc dead") s.Kill(SessionLifeTarget.Critter(s.Npc, new(), LifeState.Unharmed));
        else if (change == "hero dead") { s.Kill(SessionLifeTarget.Hero); s.Live.HeroDown = true; }
        else if (change == "hero unconscious") s.Live.HeroDown = true;
        else { s.Danger(DangerState.CombatFocus); s.Flow.EndAccepted("oid:another"); s.Flow.EndAccepted(s.Npc); }
        s.Frame();
        Assert.IsFalse(s.Opened);
        Assert.IsNull(s.Flow.AcceptedPartner);
        Assert.AreEqual(waits, s.Flow.Waiting.Count);
        if (change == "gate") { s.Danger(DangerState.None); s.Frame(); Assert.IsTrue(s.Opened, "the fight is over"); }
    }

    [TestMethod]
    public void A_panel_lets_the_npc_go_and_the_accepted_talk_is_tested_again_at_the_opening()
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Ask();
        s.Live.Blocked = true;
        s.Frame();
        Assert.IsNotNull(s.Flow.HeartbeatDialog, "it stays asked for");
        Assert.IsNull(s.Flow.AcceptedPartner);
        s.Blow();
        s.Live.Blocked = false;
        s.Frame();
        Assert.IsFalse(s.Opened, "the blow that began behind the panel refuses it");
        Assert.AreEqual(1, s.Flow.Waiting.Count);
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void A_talk_asked_in_the_npcs_turn_ends_the_round_when_nobody_fights_and_is_refused_while_a_foe_has_the_hero(RuleMode mode, bool fight)
    {
        using var s = new Scene(mode, foe: true);
        if (fight) s.Danger(DangerState.CombatFocus, s.Foe);
        s.Round();
        s.Ask();
        Assert.AreEqual(fight ? null : s.Npc, s.Flow.AcceptedPartner);
        s.Flow.OpenHeartbeatConversation();
        Assert.AreEqual(!fight, s.Opened);
        Assert.AreEqual(fight, s.Session.QueryCombatMode(SessionCombatant.Hero), "the opening leaves combat mode, the refusal does not");
        Assert.AreEqual(fight, s.Session.QueryCombatRound() is not null);
        if (!fight) return;
        Assert.AreEqual(mode == RuleMode.Steamwoven ? 1 : 0, s.Flow.Waiting.Count);
        s.Danger(DangerState.None, s.Foe);
        s.Flow.OpenHeartbeatConversation();
        Assert.AreEqual(mode == RuleMode.Steamwoven, s.Opened, "only Steamwoven keeps it until the fight is over");
    }

    [TestMethod]
    public void The_can_speak_test_is_asked_before_the_combat_gate_so_its_interrupt_ends_the_npcs_walk()
    {
        using var s = new Scene(RuleMode.Original);
        s.Ai.OrderWalk(s.Npc, new(40, 10));
        Assert.IsNotNull(s.Ai.RunOf(s.Npc));
        s.Live.Held = true;
        s.Ask();
        Assert.IsNull(s.Ai.RunOf(s.Npc));
        CollectionAssert.AreEqual(new[] { "dialog-none" }, s.Live.Reports);
    }

    [TestMethod]
    [DataRow("dead")]
    [DataRow("map")]
    [DataRow("another game")]
    public void A_waiting_talk_whose_script_would_not_ask_any_more_is_dropped(string why)
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Blow();
        s.Ask();
        Assert.AreEqual(1, s.Flow.Waiting.Count);
        if (why == "dead") s.Kill(SessionLifeTarget.Critter(s.Npc, new(), LifeState.Unharmed));
        else if (why == "map") s.Live.Map++;
        else s.Flow.ForgetAsked();
        s.Frame();
        Assert.AreEqual(0, s.Flow.Waiting.Count);
        Assert.IsFalse(s.Opened);
    }

    [TestMethod]
    public void A_waiting_talk_stays_behind_another_conversation_and_behind_the_combat_gate_and_leaves_the_npcs_walk_alone()
    {
        using var s = new Scene(RuleMode.Steamwoven);
        s.Blow();
        s.Ask();
        s.EndBlow();
        s.Ai.OrderWalk(s.Npc, new(40, 10));
        var walk = s.Ai.RunOf(s.Npc);
        Assert.IsNotNull(walk);
        s.Live.Held = true;
        s.Frame();
        s.Live.Held = false; s.Live.Open = true;
        s.Frame();
        Assert.IsFalse(s.Opened);
        Assert.IsNotNull(s.Ai.RunOf(s.Npc), "nothing asked the can-speak test, whose interrupt ends a walk");
        s.Live.Open = false;
        s.Frame();
        Assert.IsTrue(s.Opened);
    }

    [TestMethod]
    public void A_word_handed_to_a_companion_waits_past_the_limit_and_holds_back_the_scripts_of_these_two_alone()
    {
        using var s = new Scene(RuleMode.Steamwoven, foe: true);
        Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.Npc).Disposition);
        ScrDialogStart Talk(string npc) => new(new(AreaAiHostRebindTests.Map, AreaScriptHost.PcCode), new(AreaAiHostRebindTests.Map, npc), 7, 2, 5);
        // The blow holds him; the frames of this test do not end it.
        s.Blow();
        s.Flow.Waiting.Add(Talk(s.Npc), s.Live.CanSpeak.WorldMs, from: s.Foe);
        s.Flow.AskTalk(Talk(s.Foe));
        Assert.IsNull(s.Flow.HeartbeatDialog, "the one who handed it over does not begin anew");
        s.Flow.AskTalk(Talk(s.Npc));
        Assert.IsNull(s.Flow.HeartbeatDialog, "nor does the companion");
        s.Flow.Waiting.Pass(s.Live.CanSpeak.WorldMs + 10 * AreaWaitingTalks.LimitMs, held: false);
        s.Flow.OpenHeartbeatConversation();
        Assert.AreEqual(1, s.Flow.Waiting.Count, "the scene cannot go on without him");
        s.Flow.AskTalk(Talk("npc:stranger"));
        Assert.AreEqual("npc:stranger", s.Flow.HeartbeatDialog?.Npc?.Code, "nobody else is held back");
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true, true)]
    [DataRow(RuleMode.Steamwoven, false, false)]
    [DataRow(RuleMode.Original, true, false)]
    public void Only_a_follower_of_the_hero_keeps_a_handed_word(RuleMode mode, bool follows, bool kept)
    {
        using var s = new Scene(mode, foe: true);
        if (follows) Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.Npc).Disposition);
        s.Blow();
        s.Flow.Waiting.Add(new ScrDialogStart(new(AreaAiHostRebindTests.Map, AreaScriptHost.PcCode), new(AreaAiHostRebindTests.Map, s.Npc), 7, 2, 5), s.Live.CanSpeak.WorldMs, from: s.Foe);
        s.Flow.OpenHeartbeatConversation();
        Assert.AreEqual(kept ? 1 : 0, s.Flow.Waiting.Count);
        Assert.IsFalse(s.Opened);
    }

    [TestMethod]
    public void One_talk_waits_for_an_npc_and_a_second_request_renews_it()
    {
        var talks = new AreaWaitingTalks();
        ScrDialogStart Talk(string npc, int line) => new(new(1, AreaScriptHost.PcCode), new(1, npc), 7, line, 0);
        talks.Add(Talk("npc:a", 1), 100);
        talks.Add(Talk("npc:b", 1), 200);
        talks.Add(Talk("npc:a", 2), 300);
        CollectionAssert.AreEqual(new[] { ("npc:b", 1), ("npc:a", 2) }, talks.All.Select(t => (t.Talk.Npc!.Value.Code, t.Talk.Line)).ToArray());
    }
}
