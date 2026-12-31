using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Objects;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// An NPC that holds no dialog script is talked to all the same (0x54ED30 builds the talk goal for every living NPC) and answers with the generic greeting, a line over it and no window
/// (0x57CC70, 0x5681C0). Synthetic rows and texts, no original data.
/// </summary>
[TestClass]
public sealed class AreaGreeterTests
{
    private const string Hello = "Good day.";
    private static readonly CellCoord Spot = new(66, 12);

    private static AreaObjectRecord Npc(char id, int map, int? dialog = null)
    {
        var row = AreaAiHostRebindTests.NpcWith(new AreaObjectKey(new string('c', 64), map, AreaSourceKind.Mobile, null, 0, 0, new string(id, 64), 100 + id), Spot, (1, 1));
        var scripts = dialog is { } script ? new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dialog, [0, 0, script])], null)
            : new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Heartbeat, [0, 0, 1230])], null);
        // The base reaction 50 is neutral, so the line is the class group 10000 of an NPC that has not met the PC.
        return row with { EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot is not (31 or 84)), scripts, new AreaFieldValue(84, AreaPresence.Value, AreaValueOrigin.Instance, 50, [], null)] };
    }

    private static void On(RuleMode mode, Action<AreaConversationHost, GameSessionOwner, AreaObjectRecord, AreaObjectRecord> test) =>
        OnMap(mode, (snapshot, content, session, guard, talker) => test(new AreaConversationHost(snapshot, content, session), session, guard, talker));

    private static void OnMap(RuleMode mode, Action<AreaSnapshot, ScriptContent, GameSessionOwner, AreaObjectRecord, AreaObjectRecord> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-6390-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            foreach (var file in new[] { "m2m", "m2f", "f2f", "f2m" }) Write($"modules/Syn/mes/gd_cls_{file}.mes", Encoding.ASCII.GetBytes($"{{10000}}{{{Hello}}}"));
            foreach (var file in new[] { "m2m", "m2f", "f2f", "f2m" }) Write($"modules/Syn/mes/gd_npc_{file}.mes", Encoding.ASCII.GetBytes("{3000}{I yield.}"));
            // The two talks a script starts at node 5: of 880 only node 1, which node 5 does not lead to, holds an lf; a reply of 881 leads there.
            foreach (var (number, reply) in new[] { (880, "-2"), (881, "1") })
            {
                Write($"modules/Syn/scr/00{number}talk.scr", new byte[64]);
                Write($"modules/Syn/dlg/00{number}talk.dlg", Encoding.ASCII.GetBytes("{1}{Hello.}{}{}{}{}{}{2}{Flag.}{}{1}{lf 1 0}{0}{}{5}{We know you.}{}{}{}{}{gf 1 1}{6}{Leaving.}{}{1}{}{" + reply + "}{}"));
            }
            // 883 gives its attachee the dialog script 882, which marks its local flag 2 and opens its conversation; the first line marks flag 1, and its reply asks for flag 2.
            const byte Attachee = 1, Number = 3;
            Write("modules/Syn/scr/00882given.scr", AreaScriptTeleportCallTests.Program((ScrCatalogue.Action.SetLocalFlag, [(Number, 2)]), (ScrCatalogue.Action.Dialog, [(Number, 1)])));
            Write("modules/Syn/scr/00883give.scr", AreaScriptTeleportCallTests.Program((ScrCatalogue.Action.ChangeScript, [(Attachee, 0), (Number, ScrPoint.Dialog), (Number, 882)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("modules/Syn/dlg/00882given.dlg", Encoding.ASCII.GetBytes("{1}{Mine now.}{}{}{}{}{lf 1 1}{2}{Flag.}{}{1}{lf 2 1}{0}{}"));
            Write("modules/Syn/rules/gamerep.mes", Encoding.ASCII.GetBytes("{1000}{0 0 0, 5 0 0}"));
            Write("modules/Syn/mes/gamereplog.mes", Encoding.ASCII.GetBytes("{1000}{Name}"));
            Write("modules/Syn/mes/game_rp_npc_m2m.mes", Encoding.ASCII.GetBytes("{1000}{Hero}"));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var source = new AreaOwnerFixture(motionBodies: true);
            var area = source.Owner.LoadStrict();
            var guard = Npc('a', area.RuntimeMap); var talker = Npc('b', area.RuntimeMap, dialog: 777);
            var plan = new AreaSourcePlan(area.CatalogueMap, area.RuntimeMap, new(1452, 1290), 2, "maps/test", area.Inputs, []);
            var snapshot = new AreaSnapshot(new object(), 1, plan, area.Sectors, area.Terrain, [guard, talker, .. area.Objects.Where(o => o.Type != 16)], area.Visuals, area.Reconciliation, area.Endpoints);
            using var session = ConversationSessionFixture.Create(area.RuntimeMap, mode);
            test(snapshot, content, session, guard, talker);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_talk_with_an_npc_without_a_dialog_script_floats_the_greeting_and_opens_no_window(RuleMode mode) => On(mode, (host, session, guard, _) =>
    {
        var speaker = host.Greeters.Of(guard.Key);
        Assert.IsNotNull(speaker, "a click finds the guard");
        var start = host.Begin(speaker, startRefused: _ => throw new AssertFailedException("the dialog start was asked"), greetingRefused: _ => false);
        Assert.AreEqual(AreaConversationStartStatus.GenericGreeting, start.Status, start.Detail);
        Assert.IsNull(start.Conversation);
        Assert.AreEqual(Hello, start.GreetingLine, start.Detail);
        Assert.AreEqual(AreaTalkShows.Greeting, AreaTalkPresentation.Of(start));
        var line = host.Scripts.TakeFloats().Single();
        Assert.AreEqual((AreaConversationState.EntityId(guard), Hello), (line.Speaker.Code, line.Text));
        Assert.IsNull(host.ReactionOpen, "no conversation slot opens");
        Assert.IsNull(session.QueryReactionRecord(AreaConversationState.EntityId(guard)), "a greeting is no talk to remember");
    });

    [TestMethod]
    public void An_animal_without_a_dialog_script_speaks_under_Original_only() => On(RuleMode.Steamwoven, (host, session, guard, _) =>
    {
        var animal = guard with
        {
            Key = guard.Key with { ObjectIdSha256 = new string('d', 64) },
            EffectiveFields = [.. guard.EffectiveFields.Where(f => f.Slot != 36), new AreaFieldValue(36, AreaPresence.Value, AreaValueOrigin.Instance, 0x8, [], null)],
        };
        Assert.IsNull(host.Greeters.Of(animal), "Steamwoven: the click is no talk");
        session.SelectRules(RuleMode.Original);
        Assert.AreEqual(Hello, host.Begin(host.Greeters.Of(animal), greetingRefused: _ => false).GreetingLine, "Original: the switch is read at every click");
        session.SelectRules(RuleMode.Steamwoven);
        Assert.IsNull(host.Greeters.Of(animal));
        Assert.IsNotNull(host.Greeters.Of(guard.Key));
    });

    [TestMethod]
    public void A_refused_can_speak_gives_the_empty_line() => On(RuleMode.Steamwoven, (host, _, guard, _) =>
    {
        var start = host.Begin(host.Greeters.Of(guard.Key), greetingRefused: _ => true);
        Assert.IsTrue(start.EmptyLine, start.Detail);
        Assert.IsNull(start.GreetingLine);
        Assert.AreEqual(0, host.Scripts.TakeFloats().Count);
    });

    [TestMethod]
    public void A_surrendered_npc_says_its_surrender_line() => On(RuleMode.Steamwoven, (host, session, guard, _) =>
    {
        SetDanger(session, AreaConversationState.EntityId(guard), DangerState.Surrender);
        Assert.AreEqual("I yield.", host.Begin(host.Greeters.Of(guard.Key), greetingRefused: _ => false).GreetingLine);
    });

    [TestMethod]
    public void A_critter_that_left_the_party_is_talked_to_as_any_other_npc() => On(RuleMode.Steamwoven, (host, _, guard, talker) =>
    {
        var greeter = host.Greeters.Of(guard.Key)!;
        // The host still lists the companion it was, a speaker equal by value but not the same one.
        var companion = greeter with { };
        Assert.AreSame(companion, AreaGreeters.Talker(companion, () => greeter, _ => true), "while it follows");
        Assert.AreSame(greeter, AreaGreeters.Talker(companion, () => greeter, speaker => ReferenceEquals(speaker, greeter)), "after it left");
        Assert.AreSame(companion, AreaGreeters.Talker(companion, () => greeter, _ => false), "a body stays the goal's target");
        Assert.AreSame(greeter, AreaGreeters.Talker(null, () => greeter, _ => false));
        Assert.IsNull(AreaGreeters.Talker(null, () => null, _ => true));
        Assert.IsFalse(host.Greeters.Holds(companion));
        Assert.IsFalse(host.IsCarried(greeter));
    });

    [TestMethod]
    public void A_click_finds_an_npc_of_the_sectors_around_the_window_once_it_stands_in_it() => OnMap(RuleMode.Steamwoven, (snapshot, content, session, guard, talker) =>
    {
        var plan = new AreaSourcePlan(snapshot.CatalogueMap, snapshot.RuntimeMap, new(1452, 1290), 2, "maps/test", [], []);
        var around = new AreaSnapshot(new object(), 1, plan, snapshot.Sectors, snapshot.Terrain, [.. snapshot.Objects.Select(row => row.Type == 16 ? row with { Scope = AreaScope.Context } : row)], snapshot.Visuals, snapshot.Reconciliation, snapshot.Endpoints);
        var host = new AreaConversationHost(around, content, session);
        Assert.AreEqual(0, host.Speakers.Count, "the window lists only its own");
        Assert.IsNull(host.PresentTalker(talker.Key, _ => true));
        var speaker = host.AdmitCreated(around.Objects.Single(row => row.Key == talker.Key), out var refusal);
        Assert.IsNull(refusal);
        Assert.IsNotNull(speaker, "the one with a dialog script is listed when it comes in");
        Assert.AreSame(speaker, host.PresentTalker(talker.Key, _ => true));
        Assert.IsFalse(host.IsCreatedGone(speaker));
        Assert.IsNotNull(host.PresentTalker(guard.Key, _ => true), "the one without a script greets");
        Assert.IsNull(host.AdmitCreated(around.Objects.Single(row => row.Key == guard.Key), out _));
    });

    [TestMethod]
    public void A_click_finds_the_present_npc_of_the_map_and_a_critter_the_session_created() => OnMap(RuleMode.Steamwoven, (snapshot, content, session, guard, talker) =>
    {
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, 28359, new(snapshot.RuntimeMap), Spot).Object!;
        var row = guard with { Key = new AreaObjectKey(CreatedObjectRows.Source, snapshot.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0) };
        var inventory = new AreaInventoryHost([]);
        inventory.Resolver.SetCreated(new AreaCreatedCritters(session, _ => new(CreatedRowFailure.None, row)).Maps(made.Map));
        var host = new AreaConversationHost(snapshot, content, session, inventory: inventory);
        Func<AreaSpeaker, bool> here = speaker => !host.IsCreatedGone(speaker);
        string Target(AreaSpeaker speaker) => AreaConversationState.EntityId(speaker.Row);

        Assert.AreSame(host.Speakers.Single(), host.PresentTalker(talker.Key, here), "an NPC with a dialog script is the speaker it was");
        Assert.AreSame(host.Greeters.Of(guard.Key), host.PresentTalker(guard.Key, here));
        Assert.IsNull(host.PresentTalker(guard.Key, _ => false), "a body");
        var created = host.PresentTalker(row.Key, here);
        Assert.AreEqual(made.Entity, created is null ? null : Target(created));
        Assert.AreSame(created, host.TalkerOf(made.Entity, Target, here), "the goal's target is the clicked one");
        Assert.AreSame(host.Speakers.Single(), host.TalkerOf(AreaConversationState.EntityId(talker), Target, here));
        Assert.IsNull(host.TalkerOf("oid:nobody", Target, here));
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, made.Entity).Disposition);
        Assert.IsNull(host.PresentTalker(row.Key, here), "a destroyed critter is no talk target");
    });

    [TestMethod]
    public void The_dialog_speakers_stay_the_npcs_with_a_dialog_script() => On(RuleMode.Steamwoven, (host, _, guard, talker) =>
    {
        Assert.IsNull(host.Greeters.Of(talker.Key), "an NPC with a dialog script talks as before");
        Assert.IsNull(host.Greeters.Of(talker));
        Assert.IsNull(host.Greeters.Of(guard with { Type = 15 }), "a player character");
        var greeter = host.Greeters.Of(guard.Key)!;
        Assert.AreSame(greeter, host.Greeters.Of(guard.Key), "listed once");
        Assert.AreSame(greeter, host.Greeters.Named(AreaConversationState.EntityId(guard)));
        Assert.IsTrue(host.Greeters.Holds(greeter));
        Assert.IsFalse(host.Greeters.Holds(host.Speakers.Single()));
        // What scripts, companions and the dialog window ask does not depend on whom the player has pointed at.
        Assert.AreEqual(777, host.Speakers.Single().ScriptId);
        Assert.IsNull(host.Scripts.SpeakerOf(new ScrObjectRef(host.Map.RuntimeMap, AreaConversationState.EntityId(guard))));
    });

    private static AreaDialogFlowTests.Live StartedByAScript(AreaConversationHost host, string npc, int script, int point = ScrPoint.Heartbeat)
    {
        var live = new AreaDialogFlowTests.Live { Host = host, Map = host.Map.RuntimeMap };
        new AreaDialogFlow(live).BeginScriptedConversation(new ScrDialogStart(host.Scripts.Pc, new(host.Map.RuntimeMap, npc), script, 9, 5) { Point = point });
        return live;
    }

    [TestMethod]
    [DataRow(false, DisplayName = "never pointed at")]
    [DataRow(true, DisplayName = "pointed at before")]
    public void A_script_opens_its_conversation_with_an_npc_without_a_dialog_script(bool pointedAt) => On(RuleMode.Steamwoven, (host, session, guard, _) =>
    {
        var entity = AreaConversationState.EntityId(guard);
        if (pointedAt) Assert.IsNotNull(host.Greeters.Of(guard.Key));
        var live = StartedByAScript(host, entity, 880);
        Assert.AreEqual((AreaConversationStartStatus.Started, "We know you."), (live.Opened?.Status, live.Opened?.Conversation?.NpcLine?.Text), live.LastNotice);
        Assert.AreEqual(entity, AreaConversationState.EntityId(live.Opened!.Speaker!.Row));
        Assert.AreEqual(true, session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new Arcanum.Scripting.GlobalFlags.FlagId(1))).Value, "the node's action ran");
        var talk = live.Opened.Conversation!;
        talk.Select(talk.Options.Single().Token);
        Assert.AreEqual(DialogEndKind.ReturnToScript, talk.End?.Kind);
        Assert.AreEqual(AreaConversationStartStatus.ScriptRemoved, host.Resume(live.Opened.Speaker, talk.End!.ScriptLine!.Value).Status, "no dialog script to return to");
        host.EndReaction();

        // The same NPC is one speaker however often a script talks with it, and a click still meets the greeter.
        Assert.AreSame(live.Opened.Speaker, StartedByAScript(host, entity, 880).Opened?.Speaker);
        Assert.AreEqual(2, host.Speakers.Count);
        Assert.IsTrue(host.Greeters.Holds(host.PresentTalker(guard.Key, _ => true)!));
        Assert.IsNull(host.Nearest(guard.WorldX!.Value, guard.WorldY!.Value, present: speaker => speaker.ScriptId == 0));
    });

    [TestMethod]
    [DataRow(ScrPoint.Heartbeat)]
    [DataRow(ScrPoint.Dialog)]
    public void A_scripted_conversation_that_can_come_to_a_local_flag_is_refused_for_an_npc_without_a_dialog_script(int point) => On(RuleMode.Steamwoven, (host, _, guard, _) =>
    {
        var live = StartedByAScript(host, AreaConversationState.EntityId(guard), 881, point);
        Assert.AreEqual(AreaConversationStartStatus.EntryNotAdmitted, live.Opened?.Status);
        Assert.IsNull(live.Opened!.Conversation);
    });

    [TestMethod]
    public void A_script_opens_no_conversation_with_what_is_no_npc_of_the_map() => On(RuleMode.Steamwoven, (host, _, guard, _) =>
    {
        Assert.IsNull(StartedByAScript(host, "oid:nobody", 880).Opened);
        Assert.IsNull(StartedByAScript(host, AreaScriptHost.PcCode, 880).Opened);
        Assert.IsNull(host.ScriptedTalker(new ScrObjectRef(host.Map.RuntimeMap + 1, AreaConversationState.EntityId(guard))), "another map's");
        Assert.AreEqual(1, host.Speakers.Count);
    });

    [TestMethod]
    public void A_click_on_an_npc_a_change_script_gave_a_dialog_script_talks_as_that_npc() => OnMap(RuleMode.Steamwoven, (snapshot, content, session, guard, talker) =>
    {
        var host = new AreaConversationHost(snapshot, content, session);
        var use = new AreaUseScriptHost(session, snapshot.RuntimeMap, [guard, talker], [], content, AreaScriptEmptyWorld.World);
        host.Scripts.QueryHost = () => use;
        var (map, own, first) = (new SessionMapId(snapshot.RuntimeMap), AreaConversationState.EntityId(guard), AreaConversationState.EntityId(talker));
        Assert.IsTrue(host.RunCall(new(883, 0, new(map, AreaScriptHost.PcCode), new(map, own)), out var detail), detail);
        var clicked = host.PresentTalker(guard.Key, _ => true)!;
        Assert.IsTrue(host.Greeters.Holds(clicked), "a click still finds the greeter");

        var live = new AreaDialogFlowTests.Live { Host = host, Map = host.Map.RuntimeMap };
        for (var talk = 0; talk < 2; talk++)
        {
            new AreaDialogFlow(live).BeginConversation(clicked);
            Assert.AreEqual((AreaConversationStartStatus.Started, "Mine now."), (live.Opened?.Status, live.Opened?.Conversation?.NpcLine?.Text), live.Opened?.Detail);
            var speaker = live.Opened!.Speaker!;
            Assert.AreEqual((own, 1), (AreaConversationState.EntityId(speaker.Row), speaker.Index), "the NPC's own place, not the first speaker's");
            Assert.AreSame(speaker, live.OpenedFor, "the window is that speaker's");
            Assert.IsNotNull(session.QueryReactionRecord(own), "the talk is the NPC's to remember");
            Assert.IsNull(session.QueryReactionRecord(first), "the first speaker was not talked to");
            Assert.AreEqual(0b110u, use.Slot(new ScrObjectRef(snapshot.RuntimeMap, own), ScrPoint.Dialog)?.LocalFlags, "the script's flag and the line's");
            Assert.IsNull(session.QueryObjectChange(map, MapChangeKey.ForEntity(first, AreaConversationState.LocalFlagsProperty)), "the first speaker's flags");
            Assert.AreEqual("Flag.", live.Opened.Conversation!.Options.Single().Text, "the reply reads the NPC's own flag");
            host.EndReaction();
        }
        Assert.AreEqual(2, host.Speakers.Count);
    });

    [TestMethod]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{}", false, DisplayName = "leads nowhere")]
    [DataRow("{5}{A.}{}{}{}{}{gf 1 1}{6}{B.}{}{1}{gf 1 0}{0}{}", false, DisplayName = "an operand of a state operation is no node")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{-2}{}", false, DisplayName = "a line of the script is no node")]
    [DataRow("{5}{I count 1, 2.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{}", false, DisplayName = "a spoken number is no node")]
    [DataRow("{5}{g:1}{}{}{}{}{}{6}{B.}{}{1}{}{0}{}", true, DisplayName = "a generated text")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{1}{}", true, DisplayName = "a response")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{co, fl 1}", true, DisplayName = "a final line")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{jo 0 1}", true, DisplayName = "a join")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{q:1000}{}{1}{}{0}{}", true, DisplayName = "a quest reply")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{lc 1 2}", true, DisplayName = "its own reply")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{jo 0 10 lf30 1}", true, DisplayName = "a flag behind a join without a comma")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{gf 5 1 lf 2 1}{0}{}", true, DisplayName = "a condition without a comma")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{0}{gf 1 1 fl 1}", true, DisplayName = "a final line without a comma")]
    [DataRow("{5}{A.}{}{}{}{}{}{6}{B.}{}{1}{}{21}{}{20}{C.}{}{}{}{}{}{21}{D.}{}{1}{}{0}{}{22}{E.}{}{1}{lf 1 0}{0}{}", true, DisplayName = "the records behind a player record taken as a node")]
    public void What_a_start_leads_to_is_followed(string start, bool reaches)
    {
        var read = Arcanum.Data.DlgReader.Read(Encoding.ASCII.GetBytes("{1}{Hello.}{}{}{}{}{}{2}{Flag.}{}{1}{lf 1 0}{0}{}" + start), Arcanum.Data.Scripts.ScriptContent.OriginalDialogs);
        Assert.AreEqual(reaches, DialogSlotUse.Reaches(read!, 5));
    }

    [TestMethod]
    [DataRow(0x1000, CanSpeakRules.Resting, DisplayName = "asleep")]
    [DataRow(0x2000, CanSpeakRules.Unable, DisplayName = "mute")]
    [DataRow(0x20, CanSpeakRules.Unable, DisplayName = "stunned")]
    public void An_npc_without_a_dialog_script_that_cannot_speak_is_refused(int critterFlags, int answer) => CanSpeak(critterFlags, (test, speaker, _, _) => Assert.AreEqual(answer, test.DialogStart(speaker)));

    [TestMethod]
    [DataRow(DangerState.CombatFocus, DisplayName = "hostile")]
    [DataRow(DangerState.Flee, DisplayName = "fleeing")]
    public void An_npc_without_a_dialog_script_that_fights_or_flees_is_refused(DangerState state) => CanSpeak(0, (test, speaker, session, entity) =>
    {
        Assert.AreEqual(CanSpeakRules.Free, test.DialogStart(speaker));
        SetDanger(session, entity, state);
        Assert.AreEqual(CanSpeakRules.Fighting, test.DialogStart(speaker));
    });

    [TestMethod]
    public void A_dead_npc_without_a_dialog_script_is_refused() => CanSpeak(0, (test, speaker, session, entity) =>
    {
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition);
        Assert.AreEqual(CanSpeakRules.DeadAnswer, test.DialogStart(speaker));
    });

    private static void SetDanger(GameSessionOwner session, string entity, DangerState state)
    {
        var danger = session.SetDangerState(session.Version, new SessionDangerRequest
        {
            Entity = entity, State = state, Target = SessionCombatant.Hero,
            Reaction = new(new(60, CharacterRace.Human, false, false), new(CharacterRace.HalfElf, 0, 0, [], [], [], false), 30),
        });
        Assert.AreEqual(GameSessionDisposition.Changed, danger.Disposition, danger.Failure.ToString());
    }

    // A critter the session created (a monster generator's copy) with no dialog script, in the AI host's scene.
    private static void CanSpeak(int critterFlags, Action<AreaCanSpeak, AreaSpeaker, GameSessionOwner, string> check)
    {
        using var f = AreaAiHostRebindTests.Open();
        var made = f.Session.CreateObject(f.Session.Version, SessionCreatedKind.Critter, 28359, new(AreaAiHostRebindTests.Map), Spot).Object!;
        var key = new AreaObjectKey(CreatedObjectRows.Source, made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0);
        var plain = AreaAiHostRebindTests.NpcWith(key, Spot, (1, 1));
        var row = plain with { EffectiveFields = [.. plain.EffectiveFields.Where(field => field.Slot != 36), new AreaFieldValue(36, AreaPresence.Value, AreaValueOrigin.Instance, critterFlags, [], null)] };
        var created = new AreaCreatedCritters(f.Session, _ => new(CreatedRowFailure.None, row));
        f.Inventory.Resolver.SetCreated(created.Maps(made.Map));
        var steps = Arcanum.Data.Traversal.AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(0, 0), AreaAiHostRebindTests.Sector(1, 0)]);
        var host = f.Build(f.Scene(0, steps, []));
        Assert.AreEqual(1, host.SyncCreated(created.Npcs(made.Map)));
        Assert.IsTrue(AreaGreeters.IsGreeter(row));
        var test = new AreaCanSpeak(() => f.Session, () => f.Combat, () => host, speaker => f.Session.QueryNpcDead(AreaConversationState.EntityId(speaker.Row)));
        check(test, new AreaSpeaker(0, row, 0, Spot.X, Spot.Y), f.Session, made.Entity);
    }
}
