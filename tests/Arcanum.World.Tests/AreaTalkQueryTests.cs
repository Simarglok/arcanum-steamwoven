using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-050: a talk's dialog script with the shown map's use host answering its queries (<see cref="AreaScriptHost.QueryHost"/>):
/// float line (23) floats its DLG line over the speaker, get area (84) reads the shown map's map-list area, and the set widens only while a use
/// host of the talk's map answers. Invented content stack and map; no original data.</summary>
[TestClass]
public sealed class AreaTalkQueryTests
{
    private const byte Triggerer = 0, Attachee = 1, Local = 2, Number = 3;
    private const int Map = 1, AreaFlag = 100;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, int dialog)
    {
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dialog, [0, 0, dialog])], null) };
        return new(Key(index), 0, 16, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) If(Clause condition, Clause onTrue, Clause onFalse) => (condition, onTrue, onFalse);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-050-");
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
            // 790: float line 1 over the attachee, get area of the attachee into local 0, set global flag 100 when it is 7, skip default.
            Write("scr/00790float.scr", Program(
                Do(new(ScrCatalogue.Action.FloatLine, N(1), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.GetArea, (Attachee, -1), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(7)), new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // Line 1's action field holds spaces only; line 2 acts.
            Write("dlg/00790float.dlg", Encoding.Latin1.GetBytes("{1}{Not now, @pcname@, said @npcname@.}{Not now, lady.}{}{}{}{  }\n{2}{Acted.}{}{}{}{}{gf 5 1}\n"));
            // 792: get reaction of the attachee toward the triggerer into local 0, set global flag 100 when it is 62 (not the original's 50 for a non-NPC pair), skip default (ARC-DEV-178, B19).
            Write("scr/00792reaction.scr", Program(
                Do(new(ScrCatalogue.Action.GetReaction, (Attachee, -1), (Triggerer, -1), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(62)), new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00792reaction.dlg", Encoding.Latin1.GetBytes("{1}{Hello.}{}{}{}{}{}\n"));
            // 793 (ARC-SCRIPT-1563): sets global flag 100, damages the PC for 40 of type 1 (poison) and the attachee for 7 of type 0 unresistably, heals the attachee for 5, skip default; a poison talk like the installed 1059.
            Write("scr/00793damage.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.Damage, (Triggerer, -1), N(40), N(1))),
                Do(new(ScrCatalogue.Action.DamageUnresistable, (Attachee, -1), N(7), N(0))),
                Do(new(ScrCatalogue.Action.HealHitPoints, (Attachee, -1), N(5))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00793damage.dlg", Encoding.Latin1.GetBytes("{1}{Hello.}{}{}{}{}{}\n"));
            // 796 (ARC-SCRIPT-1598): damages the PC for 40, sets local flag 3 (the slot write), skip default; a run whose write must be placed before the damage applies.
            Write("scr/00796write.scr", Program(
                Do(new(ScrCatalogue.Action.Damage, (Triggerer, -1), N(40), N(1))),
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(3))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00796write.dlg", Encoding.Latin1.GetBytes("{1}{Hello.}{}{}{}{}{}\n"));
            // 794 (ARC-SCRIPT-1620, TI6): sets global flag 100, has the PC attack its attachee (the shape of the installed 1000's lines) and then the attachee attack the PC, skip default.
            Write("scr/00794attack.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.Attack, (Attachee, -1), (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.Attack, (Triggerer, -1), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00794attack.dlg", Encoding.Latin1.GetBytes("{1}{Hello.}{}{}{}{}{}\n"));
            // 795 (ARC-SCRIPT-1168): sets global flag 100, casts spell 12 on the PC with the attachee as the caster (action 48 shape), casts spell 13 on the attachee with the PC as the caster freely (118), then spell 14 on the PC with
            // no caster (61), spell 15 on the PC by the attachee free and unresistable (122), spell 16 on the attachee with no caster unresistably (136), skip default; a talk that has the NPC cast on the player like a paid service.
            Write("scr/00795cast.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.CastSpell, (Attachee, -1), N(12), (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.CastFreeSpell, (Triggerer, -1), N(13), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.CastSpellOn, N(14), (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.CastFreeUnresistableSpell, (Attachee, -1), N(15), (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.CastUnresistableSpellOn, N(16), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00795cast.dlg", Encoding.Latin1.GetBytes("{1}{Hello.}{}{}{}{}{}\n"));
            // 791 (ARC-SCRIPT-2965): sets global flag 100, then floats line 2, whose action string sets local flag 3 of the speaker's dialog slot and global flag 5.
            Write("scr/00791acting.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.FloatLine, N(2), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00791acting.dlg", Encoding.Latin1.GetBytes("{1}{Plain.}{}{}{}{}{}\n{2}{Acted.}{}{}{}{}{lf 3 1, gf 5 1}\n"));
            // 797: sets global flag 100, then floats line 2, whose action string marks an area (no installed float line does: the run stays unapplied).
            Write("scr/00797refused.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.FloatLine, N(2), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00797refused.dlg", Encoding.Latin1.GetBytes("{1}{Plain.}{}{}{}{}{}\n{2}{Acted.}{}{}{}{}{lf 3 1, mm 5}\n"));
            // 799 (ARC-SCRIPT-2965): sets global flag 100, then floats line 2, whose string clears global flag 100: the string runs after the run's other effects.
            Write("scr/00799order.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.FloatLine, N(2), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00799order.dlg", Encoding.Latin1.GetBytes("{1}{Plain.}{}{}{}{}{}\n{2}{Acted.}{}{}{}{}{gf 100 0}\n"));
            // 798 (FL6): sets its own local flag 4 (a changed working copy of the dialog attachment), then floats line 2, whose string sets local flag 3 of the same attachment: the run's end store wins, as in the original.
            Write("scr/00798clobber.scr", Program(
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(4))),
                Do(new(ScrCatalogue.Action.FloatLine, N(2), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00798clobber.dlg", Encoding.Latin1.GetBytes("{1}{Plain.}{}{}{}{}{}\n{2}{Acted.}{}{}{}{}{lf 3 1}\n"));
            // 800 (ARC-SCRIPT-3208): floats line 2, whose string changes the speaker's reaction and sets a quest state.
            Write("scr/00800reacting.scr", Program(
                Do(new(ScrCatalogue.Action.FloatLine, N(2), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("dlg/00800reacting.dlg", Encoding.Latin1.GetBytes("{1}{Plain.}{}{}{}{}{}\n{2}{Acted.}{}{}{}{}{re -5, qu1016 2}\n"));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private sealed record Talk(GameSessionOwner Session, AreaSpeaker Speaker, AreaScriptHost Host) : IDisposable
    {
        public void Dispose() => Session.Dispose();
        public ScrRunResult Run() => ScrDispatcher.RunObject(new(ScrPoint.Dialog, Host.Object(Speaker), Host.Pc, null), Host,
            new() { Rules = Session.Rules.Scripts, Admission = Host.RunAdmission });
        public bool Flag => Host.GlobalFlag(AreaFlag);
    }

    // The PC stands next to the NPC (row cell (11, 20)); the shown map's map-list row has the given area.
    private static Talk Create(ScriptContent content, int dialog, (int Area, bool StartMap)? mapArea, int useMap = Map, Func<CellCoord, int?>? startMapAreaAt = null, int reaction = 50,
        Func<string, int, int, bool, string>? damage = null, Func<string, int, string>? heal = null, Func<string, string, string>? attack = null,
        Func<string?, string, int, bool, bool, string>? cast = null, AreaObjectRecord? neighbour = null, Func<string, int?>? standardReaction = null, GameSessionOwner? heroSession = null, Func<AreaObjectRecord, string?>? npcName = null)
    {
        var session = heroSession ?? ConversationSessionFixture.Create(Map);
        var row = Row(1, dialog);
        var speaker = new AreaSpeaker(0, row, dialog, row.WorldX!.Value, row.WorldY!.Value);
        var map = new SessionMapId(Map);
        var state = new AreaConversationState(session, map, [AreaConversationState.EntityId(row)], reaction);
        var use = new AreaUseScriptHost(session, useMap, neighbour is null ? [row] : [row, neighbour], [], content,
            AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), MapArea = () => mapArea,
                StartMapAreaAt = startMapAreaAt ?? AreaScriptEmptyWorld.World.StartMapAreaAt, ScriptDamage = damage, ScriptHeal = heal, ScriptAttack = attack, ScriptCast = cast, StandardReaction = standardReaction ?? AreaScriptEmptyWorld.World.StandardReaction });
        var host = new AreaScriptHost(session, map, [speaker], state, content) { QueryHost = () => use, NpcName = npcName };
        return new(session, speaker, host);
    }

    [TestMethod]
    public void Get_reaction_of_an_NPC_that_is_no_speaker_reads_the_worlds_standard_reaction_through_the_dialog_host()
    {
        // ARC-SCRIPT-2505: the vicinity loop of Kerghan's script reads every critter's reaction; a neighbour that is no speaker is the use host's answer, the PC (no NPC) gives 50.
        WithContent(content =>
        {
            var neighbour = Row(2, 0);
            using var talk = Create(content, 792, (7, false), reaction: 62, neighbour: neighbour, standardReaction: _ => 71);
            var other = new ScrObjectRef(Map, AreaConversationState.EntityId(neighbour));
            Assert.AreEqual(71, talk.Host.ReactionOf(other, talk.Host.Pc), "a neighbour that is no dialog speaker");
            Assert.AreEqual(62, talk.Host.ReactionOf(talk.Host.Object(talk.Speaker), talk.Host.Pc), "the speaker keeps the dialog state's reaction");
            Assert.AreEqual(50, talk.Host.ReactionOf(talk.Host.Pc, talk.Host.Pc), "the PC as the looped object");
            using var without = Create(content, 792, (7, false), neighbour: neighbour);
            Assert.IsNull(without.Host.ReactionOf(other, without.Host.Pc), "a world without the answer is not modelled");
        });
    }

    [TestMethod]
    public void A_queued_line_carries_its_listener_for_the_speech_turn_and_a_line_without_one_turns_nothing()
    {
        // ARC-UI-2055 (TB26): a follower's bark and a float line reach the viewer with the object the speaker turns to; the generic greeting passes none (its turn is made at the dialog start).
        WithContent(content =>
        {
            using var talk = Create(content, 790, (7, false));
            var speaker = talk.Host.Object(talk.Speaker);
            talk.Host.Float(speaker, "Careful.", talk.Host.Pc);
            talk.Host.Float(speaker, "Hello.");
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(speaker, "Careful.", talk.Host.Pc), new AreaScriptFloat(speaker, "Hello.", null) }, talk.Host.TakeFloats().ToArray());
        });
    }

    [TestMethod]
    public void A_float_line_floats_the_speakers_line_and_get_area_reads_the_shown_maps_area()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 790, (7, false));
            Assert.AreSame(AreaScriptHost.TalkAdmission, talk.Host.RunAdmission, "no hero: the talk set without get skill");
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            CollectionAssert.AreEqual(new[] { new ScrFloatLine(790, 1, talk.Host.Object(talk.Speaker), talk.Host.Pc) }, run.Effects.Floats.ToArray());
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsTrue(talk.Flag, "get area read 7");
            // The diagnostic profile: a male PC named [PC]; the separators-only action field runs nothing.
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(talk.Host.Object(talk.Speaker), "Not now, [PC], said [NPC].", talk.Host.Pc, Script: 790, Line: 1) }, talk.Host.TakeFloats().ToArray());
            Assert.AreEqual(0, talk.Host.TakeFloats().Count);
        });
    }

    [TestMethod]
    public void A_float_line_names_the_hero_and_the_speaker_from_the_session_and_the_name_source()
    {
        // ARC-SCRIPT-2787 (0x416B00): @pcname@ is the hero's player name and @npcname@ the speaker's shown name, not the diagnostic placeholders.
        WithContent(content =>
        {
            var hero = ConversationSessionFixture.CreateWithHero(Map);
            Assert.AreEqual(GameSessionDisposition.Changed, hero.SetHeroPlayerName(hero.Version, Encoding.Latin1.GetBytes("Zed")).Disposition);
            using var talk = Create(content, 790, (7, false), heroSession: hero, npcName: row => "Wren of " + row.Type);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(talk.Host.Object(talk.Speaker), "Not now, Zed, said Wren of 16.", talk.Host.Pc, Script: 790, Line: 1) }, talk.Host.TakeFloats().ToArray());

            // A source with no text for the speaker prints an empty name; a hero with no name set prints an empty one.
            using var bare = Create(content, 790, (7, false), heroSession: ConversationSessionFixture.CreateWithHero(Map), npcName: _ => null);
            Assert.IsTrue(bare.Host.Apply(bare.Run().Effects));
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(bare.Host.Object(bare.Speaker), "Not now, , said .", bare.Host.Pc, Script: 790, Line: 1) }, bare.Host.TakeFloats().ToArray());
        });
    }

    [TestMethod]
    public void Get_area_is_zero_off_the_start_map_and_fails_its_line_on_it_without_a_place()
    {
        WithContent(content =>
        {
            using (var plain = Create(content, 790, (0, false)))
            {
                Assert.IsTrue(plain.Host.Apply(plain.Run().Effects));
                Assert.IsFalse(plain.Flag);
            }
            // The start map with area 0 and a world that cannot place the object (ARC-DEV-178: no StartMapAreaAt, or an answer of null), or a world
            // without the map list's row (outside map mode), fails the get area line alone; the lines that ran keep their effects (ARC-SCRIPT-4058).
            foreach (var mapArea in new (int, bool)?[] { (0, true), null })
            {
                using var stopped = Create(content, 790, mapArea);
                var run = stopped.Run();
                Assert.IsTrue(run.Unanswered(), mapArea?.ToString() ?? "no map list");
                Assert.IsFalse(run.Effects.IsEmpty);
            }
        });
    }

    [TestMethod]
    public void Get_area_on_the_start_map_places_the_object_by_its_location()
    {
        WithContent(content =>
        {
            // ARC-DEV-178 (B19, GA3): the speaker stands on its row's cell (11, 20), the area the world gives for it is 7.
            var asked = new List<CellCoord>();
            using (var town = Create(content, 790, (0, true), startMapAreaAt: cell => { asked.Add(cell); return 7; }))
            {
                var run = town.Run();
                Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
                Assert.AreEqual(0, run.LineFailures.Count);
                Assert.IsTrue(town.Host.Apply(run.Effects));
                Assert.IsTrue(town.Flag, "get area read 7");
                CollectionAssert.AreEqual(new[] { new CellCoord(11, 20) }, asked);
            }
            // The map-list area wins when it is set, and off the start map the answer is 0, whatever the world says.
            foreach (var mapArea in new (int, bool)[] { (7, true), (0, false) })
            {
                asked.Clear();
                using var plain = Create(content, 790, mapArea, startMapAreaAt: cell => { asked.Add(cell); return 5; });
                Assert.IsTrue(plain.Host.Apply(plain.Run().Effects));
                Assert.AreEqual(mapArea.Item1 == 7, plain.Flag, mapArea.ToString());
                Assert.AreEqual(0, asked.Count, "the location is not asked");
            }
            // A town the world cannot place (null) is the old stop.
            using var unknown = Create(content, 790, (0, true), startMapAreaAt: _ => null);
            Assert.IsTrue(unknown.Run().Unanswered());
        });
    }

    [TestMethod]
    public void Get_reaction_reads_the_speakers_reaction_toward_the_pc_and_stops_for_any_other_pair()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 792, (7, false), reaction: 62);
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsTrue(talk.Flag, "the speaker's reaction is the state's 62");
            Assert.AreEqual(62, talk.Host.ReactionOf(talk.Host.Object(talk.Speaker), talk.Host.Pc));
            Assert.AreEqual(50, talk.Host.ReactionOf(talk.Host.Pc, talk.Host.Pc), "the PC is no NPC: 50");
            Assert.IsNull(talk.Host.ReactionOf(talk.Host.Object(talk.Speaker), talk.Host.Object(talk.Speaker)), "the second object is not the PC");
            Assert.IsNull(talk.Host.ReactionOf(new ScrObjectRef(Map + 1, "npc"), talk.Host.Pc), "an object of another map");
            // Without the query host the set has no get reaction and the talk is refused at it.
            talk.Host.QueryHost = null;
            Assert.AreEqual(ScrCatalogue.Action.GetReaction, talk.Run().FirstFailure()!.Type);
        });
    }

    private static long? SpeakerLocalFlags(Talk talk) => talk.Session.QueryObjectChange(new SessionMapId(Map),
        MapChangeKey.ForEntity(AreaConversationState.EntityId(talk.Speaker.Row), AreaConversationState.LocalFlagsProperty));

    [TestMethod]
    public void A_floated_line_with_an_action_string_runs_it_for_the_speaker_and_floats_its_text()
    {
        // ARC-SCRIPT-2965 (FL4): the string runs between the PC and the floated object with no dialog open, then the text floats.
        WithContent(content =>
        {
            using var talk = Create(content, 791, (7, false));
            var run = talk.Run();
            Assert.AreEqual(1, run.Effects.Floats.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsTrue(talk.Flag, "the run's own flag");
            Assert.IsTrue(talk.Host.GlobalFlag(5), "gf 5 1 of the string");
            Assert.AreEqual(8L, SpeakerLocalFlags(talk), "lf 3 1 set bit 3 of the speaker's dialog attachment");
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(talk.Host.Object(talk.Speaker), "Acted.", talk.Host.Pc, Script: 791, Line: 2) }, talk.Host.TakeFloats().ToArray());
        });
    }

    [TestMethod]
    public void A_floated_strings_reaction_change_and_quest_state_apply_to_the_speaker()
    {
        // ARC-SCRIPT-3208 (FL7): re and qu run on the float path with no dialog open.
        WithContent(content =>
        {
            using var talk = Create(content, 800, (7, false));
            var before = talk.Host.ReactionOf(talk.Host.Object(talk.Speaker), talk.Host.Pc);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.AreEqual(before - 5, talk.Host.ReactionOf(talk.Host.Object(talk.Speaker), talk.Host.Pc));
            Assert.AreEqual(SessionQuestState.Accepted, talk.Session.QueryQuest(1016)!.Value.State);
            Assert.AreEqual("Acted.", talk.Host.TakeFloats().Single().Text);
        });
    }

    [TestMethod]
    public void A_floated_line_whose_string_holds_an_operation_no_float_line_reaches_leaves_the_run_unapplied_with_no_effect_of_the_string()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 797, (7, false));
            var run = talk.Run();
            Assert.AreEqual(1, run.Effects.Floats.Count);
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            Assert.IsFalse(talk.Flag, "nothing applied");
            Assert.IsNull(SpeakerLocalFlags(talk), "the lf before the re was not run either");
            Assert.AreEqual(0, talk.Host.TakeFloats().Count);
        });
    }

    [TestMethod]
    public void A_floated_strings_global_flag_write_comes_after_the_runs_own_effects()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 799, (7, false));
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.IsFalse(talk.Flag, "the string's gf 100 0 ran after the run's own set");
        });
    }

    [TestMethod]
    public void A_floated_strings_local_flag_in_the_runs_own_attachment_is_overwritten_by_the_runs_end_store()
    {
        // ARC-SCRIPT-2965 (FL6): 0x441980 stores the run's changed working copy of the attachment over what the string wrote.
        WithContent(content =>
        {
            using var talk = Create(content, 798, (7, false));
            var run = talk.Run();
            Assert.IsNotNull(run.Effects.Writeback);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.AreEqual(16L, SpeakerLocalFlags(talk), "bit 4 of the run's copy; bit 3 of the string is lost");
            Assert.AreEqual("Acted.", talk.Host.TakeFloats().Single().Text);
        });
    }

    [TestMethod]
    public void A_floated_strings_local_flags_and_counters_are_written_only_where_the_object_has_a_dialog_script()
    {
        // ARC-SCRIPT-2965 (FL6): 0x444F60 and 0x445020 do nothing for an object with no dialog-point script attached.
        WithContent(content =>
        {
            using var talk = Create(content, 791, (7, false));
            var state = new AreaConversationState(talk.Session, new SessionMapId(Map), [AreaConversationState.EntityId(talk.Speaker.Row)], 50);
            var npc = AreaConversationState.Npc(0);
            foreach (var has in new[] { false, true })
            {
                var ports = new AreaFloatActionPorts(state, _ => has);
                Assert.AreEqual(Arcanum.Scripting.Dialog.DialogCommandResult.Applied, ports.Execute(new Arcanum.Scripting.Dialog.LocalFlagWriteCommand(new Arcanum.Scripting.Dialog.DialogId(791), npc, 2, 1)));
                Assert.AreEqual(Arcanum.Scripting.Dialog.DialogCommandResult.Applied, ports.Execute(new Arcanum.Scripting.Dialog.CounterWriteCommand(npc, 1, 5)));
                Assert.AreEqual(has ? 4L : null, SpeakerLocalFlags(talk), $"has a script: {has}");
                Assert.AreEqual(has ? 5 : 0, ports.Read(new Arcanum.Scripting.Dialog.DialogCounterQuery(npc, 1)));
            }
        });
    }

    /// <summary>ARC-SCRIPT-1563 (GT194–GT196): a talk's damage and heal actions are applied by the dialog host through the use host's session path, in action order, the PC by its scheduler id.</summary>
    [TestMethod]
    public void A_talks_damage_and_heal_are_applied_through_the_use_hosts_session_path()
    {
        WithContent(content =>
        {
            var calls = new List<string>();
            using var talk = Create(content, 793, (7, false),
                damage: (victim, amount, type, unresistable) => { calls.Add($"damage {victim} {amount} {type} {unresistable}"); return "damaged"; },
                heal: (victim, amount) => { calls.Add($"heal {victim} {amount}"); return "healed"; });
            var npc = talk.Host.Object(talk.Speaker).Code;
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(3, run.Effects.ObjectStates.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            CollectionAssert.AreEqual(new[] { $"damage {Arcanum.Simulation.Ai.AiSchedulerRules.Pc} 40 1 False", $"damage {npc} 7 0 True", $"heal {npc} 5" }, calls);
            Assert.IsTrue(talk.Flag, "the run's other effects apply");
            Assert.AreEqual("damaged", talk.Host.LastDamage);
            Assert.AreEqual("healed", talk.Host.LastHeal);
        });
    }

    /// <summary>ARC-SCRIPT-1598: the speaker's slot write is placed before the damage applies: a run whose write is another object's (none of this host's speakers) is refused whole, the damage not applied.</summary>
    [TestMethod]
    public void A_talks_damage_is_not_applied_when_the_slot_write_cannot_be_placed()
    {
        WithContent(content =>
        {
            var calls = new List<string>();
            using var talk = Create(content, 796, (7, false), damage: (victim, amount, type, unresistable) => { calls.Add($"damage {victim}"); return "damaged"; }, heal: (_, _) => "healed");
            var own = talk.Run();
            Assert.IsNotNull(own.Effects.Writeback);
            Assert.AreEqual(1, own.Effects.ObjectStates.Count);
            Assert.IsTrue(talk.Host.Apply(own.Effects), "the speaker's own write is placed");
            Assert.AreEqual(1, calls.Count);
            // The same run applied by a host that holds no speaker for the attachee: the write cannot be placed, so the run is refused before the damage.
            var state = new AreaConversationState(talk.Session, new SessionMapId(Map), [AreaConversationState.EntityId(talk.Speaker.Row)], 50);
            var bare = new AreaScriptHost(talk.Session, new SessionMapId(Map), [], state, content) { QueryHost = talk.Host.QueryHost };
            calls.Clear();
            Assert.IsFalse(bare.Apply(own.Effects));
            Assert.AreEqual(0, calls.Count, "no damage was applied");
        });
    }

    /// <summary>ARC-SCRIPT-1620 (TI6): a talk's attack actions are applied by the dialog host through the use host's AI path, in action order, the PC by its scheduler id; a world with no AI host refuses the run whole.</summary>
    [TestMethod]
    public void A_talks_attack_is_applied_through_the_use_hosts_ai_path_and_a_world_without_it_refuses_the_run_whole()
    {
        WithContent(content =>
        {
            var calls = new List<string>();
            using var talk = Create(content, 794, (7, false), attack: (attacker, victim) => { calls.Add($"{attacker}>{victim}"); return "None"; });
            var npc = talk.Host.Object(talk.Speaker).Code;
            var pc = Arcanum.Simulation.Ai.AiSchedulerRules.Pc;
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(2, run.Effects.ObjectStates.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            CollectionAssert.AreEqual(new[] { $"{pc}>{npc}", $"{npc}>{pc}" }, calls);
            Assert.IsTrue(talk.Flag, "the run's other effects apply");
            Assert.AreEqual("None", talk.Host.LastAttack);
            using var noWorld = Create(content, 794, (7, false));
            var refused = noWorld.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, refused.Outcome, refused.FirstFailure()?.ToString());
            Assert.AreEqual(0, refused.LineFailures.Count);
            Assert.IsFalse(noWorld.Host.Apply(refused.Effects));
            Assert.IsFalse(noWorld.Flag, "nothing applied");
        });
    }

    /// <summary>ARC-SCRIPT-1563: a world that cannot damage refuses the run whole (the flag before the damage action is not applied), and without the shown map's use host the talk set holds no damage action, so the run is refused at it.</summary>
    [TestMethod]
    public void A_talks_damage_the_world_cannot_apply_refuses_the_run_whole()
    {
        WithContent(content =>
        {
            using var noWorld = Create(content, 793, (7, false));
            var run = noWorld.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsFalse(noWorld.Host.Apply(run.Effects));
            Assert.IsFalse(noWorld.Flag, "nothing applied");
            Assert.IsNull(noWorld.Host.LastDamage);
            // Damage with no heal in the world: the damage runs, the heal request alone refuses.
            using var noHeal = Create(content, 793, (7, false), damage: (_, _, _, _) => "damaged");
            Assert.IsFalse(noHeal.Host.Apply(noHeal.Run().Effects));
            Assert.IsFalse(noHeal.Flag);
            // Heal with no damage in the world's hands the other way round: the heal request alone refuses.
            using var noDamage = Create(content, 793, (7, false), heal: (_, _) => "healed");
            Assert.IsFalse(noDamage.Host.Apply(noDamage.Run().Effects));
            Assert.IsFalse(noDamage.Flag);
            // A use host of another map answers nothing for this talk: the set is the plain one and refuses at the first damage line's earlier command or at it.
            using var otherMap = Create(content, 793, (7, false), useMap: Map + 1, damage: (_, _, _, _) => "damaged", heal: (_, _) => "healed");
            Assert.AreNotEqual(0, otherMap.Run().LineFailures.Count);
            // No use host of the map: the talk set is the plain one and the run is refused at the first damage action.
            using var noQueries = Create(content, 793, (7, false), damage: (_, _, _, _) => "damaged", heal: (_, _) => "healed");
            noQueries.Host.QueryHost = null;
            var refused = noQueries.Run();
            Assert.AreEqual(ScrCatalogue.Action.Damage, refused.FirstFailure()!.Type);
        });
    }

    [TestMethod]
    public void A_talks_casts_go_to_the_use_hosts_cast_path_with_the_pc_or_the_npc_as_caster()
    {
        WithContent(content =>
        {
            var calls = new List<(string? Caster, string Target, int Spell, bool Free, bool Unresistable)>();
            using var talk = Create(content, 795, (7, false), cast: (caster, target, spell, free, unresistable) => { calls.Add((caster, target, spell, free, unresistable)); return $"cast {spell}"; });
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(5, run.Effects.ObjectStates.Count(r => r.Change == ScrObjectStateChange.CastSpell));
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsTrue(talk.Flag, "the run's flag applies with the casts");
            var npc = talk.Host.Object(talk.Speaker).Code;
            // In action order: the NPC casts spell 12 on the PC; the PC casts spell 13 freely on the NPC; spell 14 reaches the PC with no caster (then 15 free and unresistable by the NPC, 16 unresistable with no caster).
            CollectionAssert.AreEqual(new (string?, string, int, bool, bool)[] { (npc, AiSchedulerRules.Pc, 12, false, false), (AiSchedulerRules.Pc, npc, 13, true, false), (null, AiSchedulerRules.Pc, 14, false, false),
                (npc, AiSchedulerRules.Pc, 15, true, true), (null, npc, 16, false, true) }, calls);
            Assert.AreEqual("cast 16", talk.Host.LastCast);
            Assert.AreEqual("cast 16", talk.Host.QueryHost!()!.LastCast);
        });
    }

    [TestMethod]
    public void A_talks_cast_the_world_cannot_apply_refuses_the_run_whole()
    {
        WithContent(content =>
        {
            // No AI host in the world: the use host has no script cast, the dialog host refuses before anything applies.
            using var noCast = Create(content, 795, (7, false));
            var run = noCast.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsFalse(noCast.Host.Apply(run.Effects));
            Assert.IsFalse(noCast.Flag, "nothing applied");
            Assert.IsNull(noCast.Host.LastCast);
            // No use host of the map: the plain talk set holds no cast action and the run is refused at the first one.
            using var noQueries = Create(content, 795, (7, false), cast: (_, _, _, _, _) => "cast");
            noQueries.Host.QueryHost = null;
            var refused = noQueries.Run();
            Assert.AreEqual(ScrCatalogue.Action.CastSpell, refused.FirstFailure()!.Type);
        });
    }

    [TestMethod]
    public void The_talk_set_widens_only_while_a_use_host_of_its_map_answers()
    {
        WithContent(content =>
        {
            using var other = Create(content, 790, (7, false), useMap: Map + 1);
            Assert.AreSame(AreaScriptHost.Admission, other.Host.RunAdmission);
            other.Host.QueryHost = null;
            Assert.AreSame(AreaScriptHost.Admission, other.Host.RunAdmission);
            // Without the query commands the talk is refused at its float line, as before.
            Assert.AreEqual(ScrCatalogue.Action.FloatLine, other.Run().FirstFailure()!.Type);
            Assert.IsTrue(AreaScriptHost.Admission.IsSubsetOf(AreaScriptHost.TalkAdmission) && AreaScriptHost.SkillAdmission.IsSubsetOf(AreaScriptHost.SkillTalkAdmission));
            // ARC-SCRIPT-3526: with a use host of its map the talk set is the interpreter's whole set; without a hero it lacks get skill only.
            Assert.AreSame(ScrAdmissionSet.Latest, AreaScriptHost.SkillTalkAdmission);
            CollectionAssert.AreEqual(new[] { ScrCatalogue.Action.GetSkill }, ScrAdmissionSet.Latest.Actions.Except(AreaScriptHost.TalkAdmission.Actions).ToArray());
            CollectionAssert.AreEquivalent(ScrAdmissionSet.Latest.Conditions.ToArray(), AreaScriptHost.TalkAdmission.Conditions.ToArray());
        });
    }
}
