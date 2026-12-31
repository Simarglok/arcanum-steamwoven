using Arcanum.Data.Objects;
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

/// <summary>ARC-SCRIPT-2198: the state actions a talk's dialog script holds while the shown map's use host answers (<see cref="AreaScriptHost.TalkStateActions"/>): loops, play script eye candy, change script
/// of another point of an object, critter disband and create item through the use host, a transform refused whole, and the movie and end-game actions of the endings. Invented content stack and map; no original data.</summary>
[TestClass]
public sealed class AreaTalkStateTests
{
    private const byte Triggerer = 0, Attachee = 1, Number = 3;
    private const int Map = 1, AreaFlag = 100;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, int dialog, int destroy = 0, long spellFlags = 0, int type = 16, (int Point, int Script)? at = null)
    {
        var scripts = new List<AreaSparseElement> { new(ScrPoint.Dialog, [0, 0, dialog]), new(ScrPoint.Use, [0, 0, 5000]) };
        if (destroy != 0) scripts.Add(new(ScrPoint.Destroy, [0, 0, destroy]));
        if (at is { } extra) scripts.Add(new(extra.Point, [0, 0, extra.Script]));
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, scripts, null) };
        if (spellFlags != 0) fields.Add(new(19, AreaPresence.Value, AreaValueOrigin.Instance, spellFlags, [], null));
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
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
        var root = Directory.CreateTempSubdirectory("arc-script-2198-");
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
            // 800: change script at the attachee's use point to 4001, critter disband of the attachee (it follows no one), skip default.
            Write("scr/00800state.scr", Program(
                Do(new(ScrCatalogue.Action.ChangeScript, (Attachee, -1), N(ScrPoint.Use), N(4001))),
                Do(new(ScrCatalogue.Action.CritterDisband, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 801: the attachee transforms into prototype 27368 (Kerghan's change of shape), skip default.
            Write("scr/00801transform.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 805: the transform of the speaker, then eye candy 31 on the attachee and a call script in (script 806, line 0, 5 s) naming the attachee: both name the object the transform made (the installed 1105 lines 80-84's shape).
            Write("scr/00805after.scr", Program(
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(31), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.CallScriptIn, N(806), N(0), (Triggerer, -1), (Attachee, -1), N(5))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 807: an attack by the attachee on the triggerer, then the transform (the attack lands before the old NPC is destroyed); 808: the transform, then a dialog action (the run is refused whole).
            Write("scr/00807order.scr", Program(
                Do(new(ScrCatalogue.Action.Attack, (Triggerer, -1), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00808dialog.scr", Program(
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.Dialog, N(1), N(1)))));
            // 822 (ARC-SCRIPT-3915, the installed dying script 1528's shape): the transform, heal fatigue and heal hit points of the attachee, the flag, remove this script, run default. 823 (2339's shape): the transform, become prone, kill, run default.
            Write("scr/00822dyingheal.scr", Program(
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.HealFatigue, (Attachee, -1), N(100))),
                Do(new(ScrCatalogue.Action.HealHitPoints, (Attachee, -1), N(124))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.RemoveThisScript)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00823dyingkill.scr", Program(
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.BecomeProne, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 960..963 (ARC-SCRIPT-4369, ledger IAT16): effects of a dialog run applied at their line. 960: flag, kill of the attachee, a second flag; 961: the same with a dialog action after the kill; 962: a local flag set, the kill, a flag.
            Write("scr/00960killorder.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag + 1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00961killdialog.scr", Program(
                Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.Dialog, N(1), N(1)))));
            Write("scr/00962slot.scr", Program(
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(3))),
                Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag + 1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 963..965 (ARC-SCRIPT-4461, ledger IAT26): a local flag set, a kill applied at its line, then a call that ends the run: 963 calls the unreadable 964, 965 (no kill) calls itself past the call bound.
            Write("scr/00963killcall.scr", Program(
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(3))),
                Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.CallScript, N(964), N(0), (Attachee, -1), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00964unreadable.scr", [1, 2, 3]);
            Write("scr/00965deep.scr", Program(
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(3))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.CallScript, N(965), N(0), (Attachee, -1), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 828 (ARC-SCRIPT-3929, the installed altar tile script 2151's shape): kill the triggerer, the PC; the run goes on to a flag, skip default.
            Write("scr/00828killpc.scr", Program(
                Do(new(ScrCatalogue.Action.Kill, (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 898 (ARC-SCRIPT-4359 review): a once-guard local flag, a flag write, then a kill of the PC a session without a hero cannot take: the tile run is refused after the flag applied at its line.
            Write("scr/00898once.scr", Program(
                (new(ScrCatalogue.Condition.LocalFlag, N(0)), new(ScrCatalogue.Action.ReturnSkipDefault), new(0)),
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(0))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.Kill, (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 824: two transforms in one run.
            Write("scr/00824twice.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 826 (ARC-SCRIPT-3941): the transform, run default (a taking-damage script that does not skip the default).
            Write("scr/00826transform.scr", Program(Do(new(ScrCatalogue.Action.TransformObject, N(27368))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 827 (ARC-SCRIPT-3941): the attachee destroys itself (the installed 1525's shape), run default.
            Write("scr/00827destroyself.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 825 (ARC-SCRIPT-3915): a destroy script that transforms its own attachee.
            Write("scr/00825destroytransform.scr", Program(
                Do(new(ScrCatalogue.Action.TransformObject, N(27368))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 802: create item 8278 in the PC (the installed 1105 line 68's shape), skip default; the invented world holds no item prototype.
            Write("scr/00802create.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.CreateItem, N(8278), (Triggerer, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 809: create object (a critter prototype) next to the attachee, then 810: the generator 7 and the sector (2,3) toggles; skip default (ARC-SCRIPT-3562: the shared applier's steps in a talk run).
            Write("scr/00809create.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.CreateObject, N(27368), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00810toggles.scr", Program(
                Do(new(ScrCatalogue.Action.ToggleMonsterGenerator, N(7))),
                Do(new(ScrCatalogue.Action.ToggleSectorBlocked, N(2), N(3))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 811: ARC-SCRIPT-3563: the use host's one object-state path in a talk run: set faction 7, rename to 4321 and toggle invulnerability of the attachee, then a toggle state of it; 812: a toggle state; 813: a destroy; skip default.
            Write("scr/00811states.scr", Program(
                Do(new(ScrCatalogue.Action.SetFaction, (Attachee, -1), N(7))),
                Do(new(ScrCatalogue.Action.Rename, (Attachee, -1), N(4321))),
                Do(new(ScrCatalogue.Action.ToggleInvulnerability, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 815 (ARC-SCRIPT-3564): adjust stat 19 (alignment) of the PC by -200, skip default.
            Write("scr/00815adjust.scr", Program(
                Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Triggerer, 0), N(-200))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 970 (ARC-SCRIPT-3574): adjust stat 19 (alignment) of the speaker by +150, skip default.
            Write("scr/00970adjustnpc.scr", Program(
                Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Attachee, -1), N(150))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 816 (ARC-SCRIPT-3565): the speaker uses pick locks (14, modifier 5) on the triggerer (the rig's world calls every target a portal), skip default.
            Write("scr/00816pick.scr", Program(
                Do(new(ScrCatalogue.Action.UseItemWithSkill, (Attachee, -1), (12, 0), (Triggerer, 0), N(14), N(5))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 817 (ARC-SCRIPT-3565): removes its own script, skip default: on a trap object's attachment the object is destroyed.
            Write("scr/00817remove.scr", Program(
                Do(new(ScrCatalogue.Action.RemoveThisScript)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00812toggle.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00814talkdestroy.scr", Program(
                Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.Dialog, N(1), N(1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00813destroy.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 818 (ARC-SCRIPT-3526): get stat 0 (strength) of the PC into a counter (admission and query only). 819: sets the flag, then prints line 1. 820: sets the flag, then queues slide 1. 821: adds effect 5 to the PC with cause 5 (item).
            Write("scr/00818stat.scr", Program(
                Do(new(ScrCatalogue.Action.GetStat, N(0), (Triggerer, 0), (2, 0))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00819print.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.PrintLine, N(1), N(0))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00820slide.scr", Program(
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag))),
                Do(new(ScrCatalogue.Action.QueueSlide, N(1))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00821effect.scr", Program(
                Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(5), N(5))),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 803: the ending's shape: a movie through fade (103), the end of the game (132), skip default.
            Write("scr/00803ending.scr", Program(
                Do(new(ScrCatalogue.Action.Fade, N(5), N(0), N(3), N(2))),
                Do(new(ScrCatalogue.Action.EndGame)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 804: a loop over the attachee's followers with play script eye candy and a loop end, skip default (admission only).
            Write("scr/00804loop.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (2, -1))),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 4003: a destroy script that runs the default; 4004: one that returns 0 (skip default) and keeps the object (0x43CCA0 returns without destroying).
            Write("scr/04003destroy.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag + 1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/04004keep.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag + 2))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // 4010 (ARC-SCRIPT-4378): a destroy script that sets a flag, asks for a teleport of its attachee (refused after the flag applied at its line) and returns 0.
            // 4011: a destroy script whose only request is refused, so nothing of it applied.
            Write("scr/04011refused.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/04010refusedkeep.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(AreaFlag + 3))), Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private sealed record Talk(GameSessionOwner Session, AreaSpeaker Speaker, AreaScriptHost Host) : IDisposable
    {
        public AreaUseScriptHost Use { get; init; } = null!;
        public void Dispose() => Session.Dispose();
        public ScrRunResult Run() => ScrDispatcher.RunObject(new(ScrPoint.Dialog, Host.Object(Speaker), Host.Pc, null), Host,
            new() { Rules = Session.Rules.Scripts, Admission = Host.RunAdmission });
        public bool Flag => Host.GlobalFlag(AreaFlag);
    }

    private static Talk Create(ScriptContent content, int dialog, bool useHost = true, bool drops = false, Func<int, bool>? critter = null, Action<string>? made = null, Func<string, AreaScriptVitals?>? vitals = null, bool hero = false, int destroyScript = 0, Func<string, string, string>? attack = null, long spellFlags = 0, Func<string, int, int, bool>? carry = null, Func<string, NeighborDirection?>? facing = null, int type = 16, Func<int, Arcanum.Data.Characters.EffectRule?>? effects = null, (int Point, int Script)? at = null, Func<AreaScriptWorld, AreaScriptWorld>? tune = null, bool critterBase = false)
    {
        var session = hero ? ConversationSessionFixture.CreateWithHero(Map) : ConversationSessionFixture.Create(Map);
        var row = Row(1, dialog, destroyScript, spellFlags, type, at);
        // ARC-SCRIPT-3574: a speaker with stored base stats (the critter record of the combat tests) keeps the dialog script of the plain row.
        if (critterBase) { var baseRow = AreaCombatPointScriptTests.CritterRow(1, 0); row = baseRow with { EffectiveFields = [.. baseRow.EffectiveFields.Where(f => f.Slot != 31), row.EffectiveFields.Single(f => f.Slot == 31)] }; }
        var speaker = new AreaSpeaker(0, row, dialog, row.WorldX!.Value, row.WorldY!.Value);
        var map = new SessionMapId(Map);
        var state = new AreaConversationState(session, map, [AreaConversationState.EntityId(row)], 50);
        var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), DropMap = () => drops ? new TalkOpenMap() : null, Critter = critter ?? AreaScriptEmptyWorld.World.Critter, CritterMade = made ?? AreaScriptEmptyWorld.World.CritterMade, Vitals = vitals ?? AreaScriptEmptyWorld.World.Vitals, ScriptAttack = attack, CarryVitals = carry, NpcFacing = facing ?? AreaScriptEmptyWorld.World.NpcFacing };
        var use = new AreaUseScriptHost(session, Map, [row], [], content, tune?.Invoke(world) ?? world)
        {
            ItemScripts = effects is null ? null : new AreaItemScriptHost(session, [], content, effects),
        };
        var host = new AreaScriptHost(session, map, [speaker], state, content) { QueryHost = useHost ? () => use : null };
        return new(session, speaker, host) { Use = use };
    }

    [TestMethod]
    public void A_change_script_of_another_point_and_a_disband_apply_through_the_use_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 800);
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(1, run.Effects.SlotWrites.Count);
            var attachee = talk.Host.Object(talk.Speaker);
            Assert.AreEqual(5000, talk.Host.Slot(attachee, ScrPoint.Use)!.Value.Script);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.AreEqual(4001, talk.Host.Slot(attachee, ScrPoint.Use)!.Value.Script, "the use slot's script is the written one");
        });
    }

    // ARC-SCRIPT-3526 (slice 3 of epic #3523): the talk set is the interpreter's whole set, and the host answers get stat through the world service.
    [TestMethod]
    public void A_talk_run_reads_a_stat_of_the_pc_through_the_world_service()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 818, hero: true);
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(talk.Use.EffectiveStat(talk.Host.Pc, 0), talk.Host.EffectiveStat(talk.Host.Pc, 0));
            Assert.IsNotNull(talk.Host.EffectiveStat(talk.Host.Pc, 0));
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
        });
    }

    // ARC-SCRIPT-3929 (0x4488E8, 0x45D900): a script's kill of the PC applies through the shared applier, and the run goes on (the flag after it is set).
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_script_kill_of_the_pc_kills_the_hero_and_the_run_goes_on(bool tile)
    {
        WithContent(content =>
        {
            using var talk = Create(content, 828, hero: true);
            Assert.IsFalse(talk.Session.QueryLife(SessionLifeTarget.Hero).View!.Status.IsDead);
            if (tile)
            {
                var ran = talk.Use.RunPlaced(new(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(12, 20), 0, 0, 828), talk.Session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            }
            else
            {
                var run = talk.Run();
                Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop, run.FirstFailure()?.ToString());
                Assert.AreEqual(0, run.LineFailures.Count);
                Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            }
            Assert.IsTrue(talk.Session.QueryLife(SessionLifeTarget.Hero).View!.Status.IsDead);
            Assert.IsTrue(talk.Flag);
        });
    }

    // A tile run refused after a write applied at its line keeps the write, so its own (placed) slot is stored: the second step finds the once-guard flag and does nothing.
    [TestMethod]
    public void A_refused_tile_run_still_stores_its_placed_slot_when_a_write_applied_at_its_line()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 898);
            var trigger = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(12, 20), 0, 0, 898);
            var first = talk.Use.RunPlaced(trigger, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, first.Outcome, first.Detail);
            Assert.IsTrue(talk.Flag, "the flag applied at its line");
            var second = talk.Use.RunPlaced(trigger, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, second.Outcome, second.Detail + " (the once-guard local flag was not stored)");
        });
    }

    [TestMethod]
    public void A_script_kill_of_the_pc_without_a_hero_leaves_the_run_unapplied()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 828);
            var ran = talk.Use.RunPlaced(new(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(12, 20), 0, 0, 828), talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "kill of pc needs a hero");
            Assert.IsTrue(talk.Flag, "the flag after the kill applied at its line (ARC-SCRIPT-4359): the run goes on past a kill the host cannot plan, which is collected and refuses the run");
        });
    }

    // ARC-SCRIPT-3526: print line and queue slide are admitted with the whole set and no installed talk reaches them: the run is left unapplied whole.
    [TestMethod]
    [DataRow(819, "print line")]
    [DataRow(820, "queued slide")]
    public void A_talk_run_that_prints_a_line_or_queues_a_slide_is_left_unapplied(int dialog, string why)
    {
        WithContent(content =>
        {
            using var talk = Create(content, dialog);
            var run = talk.Run();
            Assert.AreEqual(ScrStop.ReturnSkipDefault, run.Stop, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            StringAssert.Contains(talk.Host.LastRejection, why);
            Assert.IsFalse(talk.Flag, "nothing of the run applied");
        });
    }

    // ARC-SCRIPT-3526: a talk's add effect is planned by the use host; one it has no rule for leaves the run unapplied whole.
    [TestMethod]
    public void A_talk_run_that_adds_an_effect_without_a_rule_is_refused_before_anything_applies()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 821, hero: true);
            var run = talk.Run();
            Assert.AreEqual(1, run.Effects.EffectChanges.Count, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            Assert.AreEqual(0, talk.Session.QueryHeroEffects()!.Effects.Count(e => e.Number == 5));
        });
    }

    [TestMethod]
    public void A_talk_run_adds_an_effect_to_the_pc_through_the_shared_applier()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 821, hero: true, effects: number => new Arcanum.Data.Characters.EffectRule(number, true, [new(Arcanum.Data.Characters.EffectAttributeKind.Stat, 0, Arcanum.Data.Characters.EffectChangeOperator.Add, 1)]));
            var run = talk.Run();
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.AreEqual(1, talk.Session.QueryHeroEffects()!.Effects.Count(e => e.Number == 5));
        });
    }

    // ARC-SCRIPT-3563 (slice 2d of epic #3523): the dialog host applies faction, rename and invulnerability through the use host's one per-request path, as a use run does.
    [TestMethod]
    public void A_talk_run_applies_faction_rename_and_invulnerability_through_the_use_host_path()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 811);
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            var attachee = talk.Host.Object(talk.Speaker);
            Assert.AreNotEqual(true, talk.Host.IsInvulnerable(attachee));
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.AreEqual(7, talk.Host.FactionOf(attachee));
            Assert.AreEqual(4321, talk.Host.NameOf(attachee));
            Assert.AreEqual(true, talk.Host.IsInvulnerable(attachee));
        });
    }

    // ARC-SCRIPT-3563: toggle state of the speaker in a talk run flips its off flag as in a use run (the run is planned by ObjectStateRefusal).
    [TestMethod]
    public void A_talk_run_toggles_the_state_of_an_npc_through_the_use_host_path()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 812);
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(ScrObjectStateChange.ToggleOff, run.Effects.ObjectStates.Single().Change);
            var attachee = talk.Host.Object(talk.Speaker);
            Assert.AreNotEqual(true, talk.Use.IsSwitchedOff(attachee));
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.AreEqual(true, talk.Use.IsSwitchedOff(attachee));
        });
    }

    // ARC-SCRIPT-3564: adjust stat is admitted in a talk run with a use host and applied through the shared applier.
    [TestMethod]
    public void A_talk_run_adjusts_the_alignment_of_the_pc_through_the_shared_applier()
    {
        WithContent(content =>
        {
            Assert.IsTrue(AreaScriptHost.TalkAdmission.Actions.Contains(ScrCatalogue.Action.AdjustStat));
            Assert.IsFalse(AreaScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.AdjustStat));
            using var talk = Create(content, 815, hero: true);
            var before = talk.Session.QueryHeroStoredStat(19);
            Assert.IsNotNull(before, "the rig has a hero");
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.AreEqual(Math.Clamp(before!.Value - 200, -1000, 1000), talk.Session.QueryHeroStoredStat(19));
        });
    }

    // ARC-SCRIPT-3574: the NPC branch of the same action: the speaker is the first object (attachee) and its stored base alignment changes, the hero's does not.
    [TestMethod]
    public void A_talk_run_adjusts_the_alignment_of_an_NPC_through_the_use_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 970, hero: true, critterBase: true);
            var hero = talk.Session.QueryHeroStoredStat(19);
            Assert.AreEqual(0, AreaWrittenCritterFields.Read(talk.Session, talk.Speaker.Row)!.Critter!.BaseStats[19]);
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.AreEqual(150, AreaWrittenCritterFields.Read(talk.Session, talk.Speaker.Row)!.Critter!.BaseStats[19]);
            Assert.AreEqual(hero, talk.Session.QueryHeroStoredStat(19), "the hero's alignment is untouched");
        });
    }

    // ARC-SCRIPT-3565 (SX3): a talk run's use item with skill starts through the use host's AI path; without the starter the run is refused whole.
    [TestMethod]
    public void A_talk_run_starts_a_use_item_with_skill_through_the_use_host()
    {
        WithContent(content =>
        {
            foreach (var ai in new[] { true, false })
            {
                using var talk = Create(content, 816);
                var asked = new List<(string Target, int Skill, int Modifier)>();
                var door = new AreaScriptOpenable(new SessionOpenable(new SessionMapId(Map), "oid:door"), new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Portal, 0, 0, 0), new Arcanum.Simulation.Locks.PortalArt(true, 3, 7), 3);
                var use = new AreaUseScriptHost(talk.Session, Map, [talk.Speaker.Row], [], content, AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), Openable = _ => door,
                    ScriptUseItemWithSkill = ai ? (_, _, target, skill, modifier) => { asked.Add((target, skill, modifier)); return "started"; } : null });
                talk.Host.QueryHost = () => use;
                var run = talk.Run();
                Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
                Assert.AreEqual(0, run.LineFailures.Count);
                Assert.AreEqual(ai, talk.Host.Apply(run.Effects), talk.Host.LastRejection);
                CollectionAssert.AreEqual(ai ? new[] { (AreaScriptHost.PcCode, 14, 5) } : [], asked);
                Assert.AreEqual(ai ? "started" : null, talk.Host.LastSkillUse);
            }
        });
    }

    // ARC-SCRIPT-3565 (E3): the dialog host destroys a trap object whose script became 0 through the use host (a rig: the attached object is a trap of type 17).
    [TestMethod]
    public void A_talk_run_whose_attachee_is_a_trap_that_removes_its_script_destroys_it_through_the_use_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 817, type: Arcanum.Data.Combat.CombatFieldReader.TrapType);
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(talk.Host.Object(talk.Speaker), run.Effects.DestroyTrapObject);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.AreEqual(SessionObjectCondition.Destroyed, talk.Session.QueryObjectCondition(new SessionMapId(Map), AreaConversationState.EntityId(talk.Speaker.Row), Arcanum.Simulation.Combat.DamageableObjectKind.Trap));
        });
    }

    // ARC-SCRIPT-3563 (review): a dialog action after a destroy of its own NPC leaves the run unapplied whole.
    [TestMethod]
    public void A_talk_run_with_a_destroy_of_the_speaker_and_a_dialog_action_is_refused_whole()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 814);
            var run = talk.Run();
            var attachee = talk.Host.Object(talk.Speaker);
            if (run.LineFailures.Count > 0) return;   // the interpreter's own dialog gates may stop it first
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, attachee.Map, attachee.Code));
        });
    }

    // ARC-SCRIPT-3563: a destroy of the speaker takes the NPC out of the world through the same path; without the shown map's use host the set does not admit the action at all (nothing runs, nothing applies).
    [TestMethod]
    public void A_talk_run_destroys_an_npc_through_the_use_host_path_and_needs_the_use_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 813);
            var run = talk.Run();
            Assert.AreEqual((ScrOutcome.SkipDefault, ScrStop.ReturnSkipDefault), (run.Outcome, run.Stop), run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            var attachee = talk.Host.Object(talk.Speaker);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, attachee.Map, attachee.Code), "the speaker is out of the world");
        });
        WithContent(content =>
        {
            using var talk = Create(content, 813, useHost: false);
            var run = talk.Run();
            Assert.AreEqual(ScrCatalogue.Action.Destroy, run.FirstFailure()!.Type, "no use host: the destroy is outside the set");
        });
    }

    [TestMethod]
    public void A_non_speaker_npc_of_the_shown_map_meets_the_dialog_gates_through_the_use_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 800);
            var other = new ScrObjectRef(Map, "oid:" + new string('z', 64));
            Assert.AreEqual(ScrDialogState.Normal, talk.Host.DialogState(other), "no row on the shown map: normal");
            Assert.AreEqual(ScrDialogState.Normal, talk.Host.DialogState(talk.Host.Pc));
        });
    }

    // ARC-SCRIPT-2464: the speaker meets the surrendered and mind-controlled gates as any NPC of the map, through the shown map's use host; without that host only its dead gate is modelled.
    [TestMethod]
    public void The_speaker_meets_the_surrendered_and_mind_controlled_gates_through_the_use_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 800, spellFlags: AreaUseScriptHost.MindControlledFlag);
            var speaker = talk.Host.Object(talk.Speaker);
            Assert.AreEqual(ScrDialogState.MindControlled, talk.Host.DialogState(speaker));
            Assert.AreEqual(GameSessionDisposition.Changed, talk.Session.SetDangerState(talk.Session.Version, new SessionDangerRequest { Entity = speaker.Code, State = DangerState.Surrender, Target = SessionCombatant.Hero }).Disposition);
            Assert.AreEqual(ScrDialogState.Surrendered | ScrDialogState.MindControlled, talk.Host.DialogState(speaker));
            Assert.AreEqual(GameSessionDisposition.Changed, talk.Session.Kill(talk.Session.Version, SessionLifeTarget.Critter(speaker.Code, new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);
            Assert.AreEqual(ScrDialogState.Dead | ScrDialogState.Surrendered | ScrDialogState.MindControlled, talk.Host.DialogState(speaker));
            Assert.AreEqual(ScrDialogState.Normal, talk.Host.DialogState(talk.Host.Pc));
        });
        WithContent(content =>
        {
            using var talk = Create(content, 800, useHost: false, spellFlags: AreaUseScriptHost.MindControlledFlag);
            var speaker = talk.Host.Object(talk.Speaker);
            Assert.AreEqual(GameSessionDisposition.Changed, talk.Session.Kill(talk.Session.Version, SessionLifeTarget.Critter(speaker.Code, new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);
            Assert.AreEqual(ScrDialogState.Dead, talk.Host.DialogState(speaker), "no use host of the map: the dead gate alone");
        });
    }

    [TestMethod]
    public void A_transform_of_the_speaker_makes_a_critter_on_its_tile_and_destroys_the_npc()
    {
        WithContent(content =>
        {
            var made = new List<string>();
            using var talk = Create(content, 801, critter: prototype => prototype == 27368, made: made.Add, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0));
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsTrue(talk.Flag, "the run's other effects apply");
            var critter = talk.Use.LastTransformed ?? throw new AssertFailedException("no critter made");
            Assert.AreEqual(new CellCoord(11, 20), critter.Cell, "on the old NPC's tile");
            Assert.AreEqual(27368 + AreaPrototypeItems.PrototypeOffset, critter.Prototype, "the prototype file is the script's number + 20 (F1)");
            CollectionAssert.AreEqual(new[] { critter.Entity }, made, "the host is told of the made critter");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)), "the old NPC is destroyed");
        });
    }

    private static AreaScriptWorld WithItem(AreaScriptWorld world, int points) => world with
    {
        Item = number => number == 27368 ? new AreaPrototypeItem(new(SessionItemType.Generic, 27388, 7001, 27388), 0x1234, new(1)) { Condition = new Arcanum.Simulation.Items.ItemCondition(points, 0, 0, false) } : null,
    };

    // The original (0x447220 case 0x28) puts the new item into a holder only for an old object that was an item held by one: a creature's lies on its tile, with its share of hit points (30 of 40: 75 %, a damage of 25 * 21 / 100).
    [TestMethod]
    [DataRow(40, 0), DataRow(30, 5), DataRow(1, 20)]
    public void A_transform_into_an_item_lays_it_on_the_tile_with_the_share_of_hit_points(int hitPoints, int damage)
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, hero: true, vitals: _ => new AreaScriptVitals(hitPoints, 40, 20, 20, 0), facing: _ => NeighborDirection.XMinus, tune: world => WithItem(world, 21));
            var old = AreaConversationState.EntityId(talk.Speaker.Row);
            Assert.AreNotEqual(GameSessionDisposition.Rejected, talk.Session.ForceJoinParty(talk.Session.Version, old).Disposition);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.IsTrue(talk.Flag, "the run's other effects apply");
            var laid = talk.Session.QueryPlacedItems().Single();
            Assert.AreEqual((27388, Map, new CellCoord(11, 20)), (laid.Kind.Prototype, laid.Map.RuntimeMap, laid.Cell), "on the creature's tile");
            Assert.AreEqual(damage, talk.Session.QueryItemCondition(laid.Entity, new(21, 0, 0, false))!.Value.Damage);
            Assert.AreEqual(0, talk.Session.QueryPcInventory().Count, "nobody is given it");
            Assert.IsNull(talk.Use.LastTransformed, "no critter was made");
            Assert.IsNull(talk.Session.QueryNpcPlace(laid.Entity), "an item has no facing");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, old));
            Assert.IsFalse(talk.Session.QueryCompanion(old).LedByPc, "it left the party");
        });
    }

    // F6 with an item: a destroy script that returns 0 keeps the creature and the item lies there; the original ignores the answer.
    [TestMethod]
    public void A_creature_whose_destroy_script_keeps_it_still_leaves_the_item()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), destroyScript: 4004, tune: world => WithItem(world, 21));
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.AreEqual(1, talk.Session.QueryPlacedItems().Count);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)));
        });
    }

    // A destroy script that could not apply leaves everything as it was: the laid item goes again and the creature stays.
    [TestMethod]
    public void A_refused_transform_into_an_item_leaves_no_item()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, vitals: _ => new AreaScriptVitals(30, 40, 20, 20, 0), destroyScript: 4011, tune: world => WithItem(world, 21));
            var old = talk.Host.Object(talk.Speaker);
            Assert.IsNull(talk.Use.ApplyTransform(new(ScrObjectStateChange.Transform, old, 27368)));
            Assert.AreEqual(0, talk.Session.QueryPlacedItems().Count);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, old.Code));
        });
    }

    // The AI host reads the recorded place once, when it is told of the critter: the facing is there by then, for a hurt one (the shares sync the host) and a whole one.
    [TestMethod]
    [DataRow(40), DataRow(20)]
    public void The_facing_of_a_created_critters_transform_is_recorded_before_the_host_is_told(int hitPoints)
    {
        WithContent(content =>
        {
            GameSessionOwner? owner = null;
            var seen = new List<NeighborDirection?>();
            void Told(string entity) => seen.Add(owner!.QueryNpcPlace(entity)?.Facing);
            using var talk = Create(content, 801, critter: _ => true, vitals: _ => new AreaScriptVitals(hitPoints, 40, 20, 20, 0), facing: _ => NeighborDirection.XMinus, made: Told, carry: (entity, _, _) => { Told(entity); return true; },
                tune: world => world with
                {
                    CreatedRow = entity => owner!.QueryCreatedObject(entity) is { } made ? AreaAiHostRebindTests.NpcWith(new("created", Map, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(entity), 0), made.Cell, (1, 1)) : null,
                    TransformMade = Told,
                });
            owner = talk.Session;
            var old = talk.Session.CreateObject(talk.Session.Version, SessionCreatedKind.Critter, 27411, new(Map), new(14, 22)).Object!;
            Assert.IsNotNull(talk.Use.ApplyTransform(new(ScrObjectStateChange.Transform, new(Map, old.Entity), 27368)));
            Assert.AreEqual(hitPoints == 40 ? 2 : 3, seen.Count);
            Assert.IsTrue(seen.All(facing => facing == NeighborDirection.XMinus), string.Join(",", seen));
        });
    }

    [TestMethod]
    public void A_created_creature_gives_the_item_of_its_own_prototype()
    {
        WithContent(content =>
        {
            var asked = new List<(int, int)>();
            var told = new List<string>();
            GameSessionOwner? owner = null;
            using var talk = Create(content, 801, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), tune: world => WithItem(world, 21) with
            {
                TakenBack = (creature, item) => { asked.Add((creature, item)); return 27400; },
                Item = number => number == 27380 ? new AreaPrototypeItem(new(SessionItemType.Generic, 27400, 7001, 27400), 0x1234, new(1)) : null,
                CreatedRow = entity => owner!.QueryCreatedObject(entity) is { } made ? AreaAiHostRebindTests.NpcWith(new("created", Map, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(entity), 0), made.Cell, (1, 1)) : null,
                TransformMade = told.Add,
            });
            owner = talk.Session;
            var creature = talk.Session.CreateObject(talk.Session.Version, SessionCreatedKind.Critter, 990191, new(Map), new(14, 22)).Object!;
            var made = talk.Use.ApplyTransform(new(ScrObjectStateChange.Transform, new(Map, creature.Entity), 27368));
            var laid = talk.Session.QueryPlacedItems().Single();
            Assert.AreEqual((27400, new CellCoord(14, 22), laid.Entity), (laid.Kind.Prototype, laid.Cell, made!.Value.Code));
            Assert.IsTrue(asked.All(one => one == (990191, 27388)), "asked by file numbers");
            Assert.IsNull(talk.Session.QueryCreatedObject(creature.Entity));
            CollectionAssert.AreEqual(new[] { laid.Entity }, told, "the AI host lets the creature go at once");
        });
    }

    [TestMethod]
    public void A_transform_gives_the_made_critter_the_old_npcs_facing_as_its_recorded_place()
    {
        WithContent(content =>
        {
            var asked = new List<string>();
            using var talk = Create(content, 801, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0),
                facing: entity => { asked.Add(entity); return NeighborDirection.XPlusYMinus; });
            var run = talk.Run();
            Assert.IsTrue(talk.Host.Apply(run.Effects), run.FirstFailure()?.ToString());
            var critter = talk.Use.LastTransformed ?? throw new AssertFailedException("no critter made");
            CollectionAssert.AreEqual(new[] { AreaConversationState.EntityId(talk.Speaker.Row) }, asked, "the old NPC's facing is asked once (ARC-SCRIPT-2519, F2: its rotation goes to the new critter)");
            Assert.AreEqual(new SessionNpcPlace(critter.Entity, new(Map), new(11, 20), NeighborDirection.XPlusYMinus), talk.Session.QueryNpcPlace(critter.Entity), "the critter stands on the old tile in the old facing, and a save keeps it");
        });
    }

    // The rotation goes over whoever the old NPC is, a follower of the hero too (0x447E89, ARC-RENDER-5886).
    [TestMethod]
    public void A_transform_of_a_follower_of_the_hero_gives_the_made_critter_its_facing()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), hero: true, facing: _ => NeighborDirection.XPlusYMinus);
            var old = AreaConversationState.EntityId(talk.Speaker.Row);
            Assert.AreNotEqual(GameSessionDisposition.Rejected, talk.Session.ForceJoinParty(talk.Session.Version, old).Disposition);
            Assert.IsTrue(talk.Session.QueryCompanion(old).LedByPc);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.IsFalse(talk.Session.QueryCompanion(old).LedByPc, "the old NPC left the party");
            Assert.AreEqual(NeighborDirection.XPlusYMinus, talk.Session.QueryNpcPlace(talk.Use.LastTransformed!.Entity)?.Facing);
        });
    }

    [TestMethod]
    public void A_refused_transform_leaves_no_recorded_place_of_the_critter_it_took_away()
    {
        WithContent(content =>
        {
            string? entity = null;
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(20, 40, 20, 20, 0), carry: (e, _, _) => { entity = e; return false; },
                facing: _ => NeighborDirection.XMinus);
            Assert.IsFalse(talk.Host.Apply(talk.Run().Effects));
            Assert.IsNotNull(entity, "the carry was reached");
            Assert.IsNull(talk.Session.QueryNpcPlace(entity!), "the made critter went again and left no place");
        });
    }

    [TestMethod]
    public void A_transform_with_no_known_facing_records_no_place()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), facing: _ => null);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.IsNull(talk.Session.QueryNpcPlace(talk.Use.LastTransformed!.Entity), "the critter keeps its prototype's facing");
        });
    }

    [TestMethod]
    public void The_later_requests_of_a_run_after_a_transform_name_the_made_critter()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 805, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0));
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(ScrTransformedObject.Is(run.Effects.EyeCandies.Single().Object), "the run names the placeholder after the transform");
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            var critter = talk.Use.LastTransformed!;
            Assert.AreEqual(critter.Entity, talk.Host.TakeEyeCandies().Single().Object.Code, "the eye candy plays on the new critter");
            var call = talk.Session.QueryScriptCalls().Single().Call;
            Assert.AreEqual(critter.Entity, call.Attachee?.Entity, "the deferred call names the new critter (F11, F12)");
            Assert.AreEqual(806, call.Script);
        });
    }

    [TestMethod]
    public void The_requests_before_a_transform_apply_before_the_old_npc_is_destroyed()
    {
        WithContent(content =>
        {
            Talk? talk = null;
            var destroyedAtAttack = new List<bool>();
            talk = Create(content, 807, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0),
                attack: (attacker, victim) => { destroyedAtAttack.Add(AreaUseScriptHost.Destroyed(talk!.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row))); return "ok"; });
            using (talk)
            {
                var run = talk.Run();
                Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
                Assert.AreEqual(0, run.LineFailures.Count);
                Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Use.TalkStateRefusal(run.Effects, out _));
                CollectionAssert.AreEqual(new[] { false }, destroyedAtAttack, "the attack of the old NPC lands while it still stands");
                Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)));
            }
        });
    }

    // ARC-SCRIPT-2506 (TI5, F2, F3, 0x43D530): the made critter takes the old NPC's hit-point and fatigue percentages through the world's life; the damage is the share of its own maxima, hit points at most maximum - 1.
    [TestMethod]
    public void The_made_critter_carries_the_hit_point_and_fatigue_shares_of_the_old_npc()
    {
        Assert.AreEqual((50, 10), AreaUseScriptHost.TransformDamage(50, 100, 50, 20));
        Assert.AreEqual((0, 0), AreaUseScriptHost.TransformDamage(100, 100, 100, 20), "a full critter carries no damage");
        Assert.AreEqual((0, 0), AreaUseScriptHost.TransformDamage(130, 100, 101, 20), "a percentage above 100 stores no negative damage");
        Assert.AreEqual((99, 20), AreaUseScriptHost.TransformDamage(0, 100, 0, 20), "hit points stop one short of the maximum; fatigue is not clamped");
        Assert.AreEqual((30, 6), AreaUseScriptHost.TransformDamage(70, 100, 66, 20), "the damage rounds down");
        WithContent(content =>
        {
            var carried = new List<(string, int, int)>();
            // 20 of 40 hit points (50 %), 10 of 20 fatigue (50 %); 7 of 9 hit points would be 77 %.
            using var talk = Create(content, 801, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(20, 40, 10, 20, 0),
                carry: (entity, hitPoints, fatigue) => { carried.Add((entity, hitPoints, fatigue)); return true; });
            var run = talk.Run();
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Use.TalkStateRefusal(run.Effects, out _));
            var critter = talk.Use.LastTransformed!;
            CollectionAssert.AreEqual(new[] { (critter.Entity, 50, 50) }, carried);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)));
        });
        WithContent(content =>
        {
            var carried = new List<(string, int, int)>();
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), carry: (e, h, f) => { carried.Add((e, h, f)); return true; });
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.AreEqual(0, carried.Count, "a full NPC needs no carry");
        });
        WithContent(content =>
        {
            // The life refuses the share: the made critter goes again and the old NPC stays.
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(20, 40, 20, 20, 0), carry: (_, _, _) => false);
            Assert.IsFalse(talk.Host.Apply(talk.Run().Effects));
            Assert.IsNull(talk.Use.LastTransformed);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)));
            Assert.AreEqual(0, talk.Session.QueryCreatedObjects(new SessionMapId(Map)).Count, "no second critter is left");
        });
        WithContent(content =>
        {
            // A maximum of 0 is refused (the original divides by it without a guard).
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(0, 0, 20, 20, 0), carry: (_, _, _) => true);
            StringAssert.Contains(talk.Use.TalkStateRefusal(talk.Run().Effects, out _) ?? "", "maximum of 0");
        });
    }

    // ARC-SCRIPT-2506 (F6): the old NPC's destroy script runs first; the default lets the destroy go on, a return of 0 keeps the old NPC while the made critter stands.
    [TestMethod]
    public void The_old_npcs_destroy_script_runs_first_and_a_skip_default_keeps_it()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), destroyScript: 4003);
            var run = talk.Run();
            Assert.IsNull(talk.Use.TalkStateRefusal(run.Effects, out _));
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsTrue(talk.Host.GlobalFlag(AreaFlag + 1), "the destroy script ran");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)));
            Assert.IsNotNull(talk.Use.LastTransformed);
        });
        WithContent(content =>
        {
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), destroyScript: 4004);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.IsTrue(talk.Host.GlobalFlag(AreaFlag + 2), "the destroy script ran");
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)), "the refusal keeps the old NPC");
            Assert.IsNotNull(talk.Use.LastTransformed, "the made critter stands (F6)");
            Assert.AreEqual(1, talk.Session.QueryCreatedObjects(new SessionMapId(Map)).Count);
        });
    }

    // ARC-SCRIPT-4378 (IAD4): the old NPC's destroy script refused after a line applied keeps its answer: 0 keeps the old NPC and the made critter stands, nothing is undone (the flag line applied, so the script is not run again on a retry).
    [TestMethod]
    public void A_refused_destroy_script_of_the_old_npc_that_applied_a_line_answers_as_its_script_does()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), destroyScript: 4010);
            Assert.IsTrue(talk.Host.Apply(talk.Run().Effects));
            Assert.IsTrue(talk.Host.GlobalFlag(AreaFlag + 3), "the destroy script ran, its flag applied at its line");
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)), "the answer 0 keeps the old NPC");
            Assert.IsNotNull(talk.Use.LastTransformed, "the made critter stands, the transform is not undone");
        });
    }

    // ARC-SCRIPT-2506 (F5): the destroy takes the old NPC out of its NPC leader's array and frees what it led.
    [TestMethod]
    public void The_destroy_of_a_transform_unlinks_the_old_npc_from_its_leaders_and_followers()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0));
            var old = AreaConversationState.EntityId(talk.Speaker.Row);
            const string leader = "npc-leader", led = "npc-led";
            Assert.AreEqual(GameSessionDisposition.Changed, talk.Session.ForceJoinLeader(talk.Session.Version, old, leader).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, talk.Session.ForceJoinLeader(talk.Session.Version, led, old).Disposition);
            var run = talk.Run();
            Assert.IsNull(talk.Use.TalkStateRefusal(run.Effects, out _), "a leader or follower is no longer a refusal");
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            Assert.IsNull(talk.Session.QueryLeader(old));
            Assert.AreEqual(0, talk.Session.QueryFollowers(leader).Count);
            Assert.IsNull(talk.Session.QueryLeader(led));
        });
    }

    [TestMethod]
    public void A_dialog_action_in_the_run_of_a_transform_leaves_the_run_unapplied()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 808, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0));
            var run = talk.Run();
            Assert.IsNotNull(run.Effects.Dialog, run.FirstFailure()?.ToString());
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            Assert.IsNull(talk.Use.LastTransformed, "nothing was made");
        });
    }

    [TestMethod]
    public void A_transform_the_host_cannot_make_refuses_the_run_whole_before_anything_applies()
    {
        WithContent(content =>
        {
            AreaScriptVitals? Full(string _) => new AreaScriptVitals(40, 40, 20, 20, 0);
            // No critter prototype the world knows.
            using (var talk = Create(content, 801, vitals: Full))
            {
                var run = talk.Run();
                Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
                Assert.AreEqual(0, run.LineFailures.Count);
                Assert.IsFalse(talk.Host.Apply(run.Effects));
                Assert.IsFalse(talk.Flag, "the flag before the transform was not applied: the run is refused whole");
                Assert.IsNull(talk.Use.LastTransformed);
            }
            // A speaker that is hurt while the world has no life to carry the share: refused whole.
            using (var talk = Create(content, 801, critter: prototype => true, vitals: _ => new AreaScriptVitals(39, 40, 20, 20, 0)))
            {
                var run = talk.Run();
                Assert.IsFalse(talk.Host.Apply(run.Effects));
                Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, AreaConversationState.EntityId(talk.Speaker.Row)));
            }
            // Vitals the world cannot give: the shares cannot be carried either.
            using (var talk = Create(content, 801, critter: prototype => true))
                Assert.IsFalse(talk.Host.Apply(talk.Run().Effects));
            // A speaker whose own destroy script would run first (the original keeps the old object when that script refuses).
            using (var talk = Create(content, 801, critter: prototype => true, vitals: Full, destroyScript: 4002))
            {
                var run = talk.Run();
                StringAssert.Contains(talk.Use.TalkStateRefusal(run.Effects, out _) ?? "", "destroy script 4002");
                Assert.IsFalse(talk.Host.Apply(run.Effects));
            }
            // Without the shown map's use host the set does not hold the action at all: the run is refused before it runs.
            using (var talk = Create(content, 801, useHost: false))
                Assert.AreEqual(ScrCatalogue.Action.TransformObject, talk.Run().FirstFailure()?.Type);
        });
    }

    // ARC-SCRIPT-4217: the use host's entry points name the refused line, its command and the planner's reason in the run-time record.
    [TestMethod]
    [DataRow("use-script RunPlaced")]
    [DataRow("use-script RunHeartbeat")]
    [DataRow("use-script RunBust")]
    public void A_refused_run_of_the_use_host_records_the_line_command_and_reason(string hostName)
    {
        WithContent(content =>
        {
            var point = hostName.EndsWith("Bust", StringComparison.Ordinal) ? ScrPoint.Bust : ScrPoint.Heartbeat;
            using var talk = Create(content, 802, at: (point, 802));
            var row = Row(1, 802, type: 16, at: (point, 802));
            ScrRefusalRecord.Shared.Clear();
            var ran = hostName switch
            {
                "use-script RunPlaced" => talk.Use.RunPlaced(new(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(12, 20), 0, 0, 802), talk.Session.Rules.Scripts),
                "use-script RunHeartbeat" => talk.Use.RunHeartbeat(row, point, talk.Session.Rules.Scripts),
                _ => talk.Use.RunBust(AreaUseScriptHost.EntityId(row), talk.Host.Pc, talk.Session.Rules.Scripts),
            };
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            var entry = ScrRefusalRecord.Shared.Entries().Single(e => e.Kind == ScrRecordKind.EffectsRejected && e.Script == 802 && e.Host == hostName);
            Assert.AreEqual((1, "action " + ScrCatalogue.Action.CreateItem), (entry.Line, entry.Command), entry.Reason);
            Assert.AreEqual(ran.Detail, entry.Reason, "the planner's reason, once");
        });
    }

    [TestMethod]
    public void A_create_item_without_an_item_prototype_refuses_the_run_whole()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 802);
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            Assert.IsFalse(talk.Flag);
        });
    }

    // ARC-SCRIPT-3562 (exe 0x447220 case 0x34: no point gate): a talk run's create object makes the critter through the shared applier; without the use host the run is refused whole.
    [TestMethod]
    public void A_create_object_in_a_talk_run_makes_the_critter_through_the_shared_applier()
    {
        WithContent(content =>
        {
            var made = new List<string>();
            using var talk = Create(content, 809, drops: true, critter: prototype => prototype == 27368, made: made.Add);
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Use.TalkStateRefusal(run.Effects, out _));
            Assert.IsTrue(talk.Flag);
            Assert.AreEqual(1, talk.Session.QueryCreatedObjects(new SessionMapId(Map)).Count);
            Assert.AreEqual(1, made.Count);
            Assert.AreEqual(1, talk.Use.TakeCreations().Count);
        });
        WithContent(content =>
        {
            using var talk = Create(content, 809, useHost: false, drops: true, critter: prototype => prototype == 27368);
            var run = talk.Run();
            Assert.AreEqual(ScrCatalogue.Action.CreateObject, run.FirstFailure()!.Type, "the talk set holds create object only while the shown map's use host answers");
            Assert.IsFalse(talk.Flag);
        });
        WithContent(content =>
        {
            // A prototype that is no critter and no item is refused before anything applies.
            using var talk = Create(content, 809, drops: true, critter: _ => false);
            var run = talk.Run();
            StringAssert.Contains(talk.Use.TalkStateRefusal(run.Effects, out _) ?? "", "no item prototype and no critter prototype");
            Assert.IsFalse(talk.Host.Apply(run.Effects));
            Assert.IsFalse(talk.Flag);
        });
    }

    // ARC-SCRIPT-3562 (exe 0x447220 cases 0x6A, 0x6E): the sector and generator toggles of a talk run end in the state the run left them in.
    [TestMethod]
    public void The_sector_and_generator_toggles_of_a_talk_run_apply_through_the_shared_applier()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 810);
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.AreEqual(2, run.Effects.WorldChanges.Count);
            Assert.IsFalse(talk.Session.QueryGeneratorSlot(7)?.Blocked ?? false);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Use.TalkStateRefusal(run.Effects, out _));
            Assert.IsTrue(talk.Session.QueryGeneratorSlot(7)?.Blocked);
            Assert.IsTrue(talk.Session.QuerySectorBlocked(new SessionMapId(Map), 2, 3));
        });
    }

    [TestMethod]
    public void A_movie_and_the_end_of_the_game_reach_the_viewer_through_the_talk_host()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 803);
            var run = talk.Run();
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects));
            var fades = new Queue<AreaScriptFade>();
            Assert.IsTrue(AreaScriptFades.Take(talk.Host, null, fades), "the end of the game is taken from the talk host");
            CollectionAssert.AreEqual(new[] { 3 }, fades.Select(f => f.Movie).ToArray(), "the movie is taken from the talk host");
            Assert.IsFalse(AreaScriptFades.Take(talk.Host, null, fades), "taken once");
            Assert.AreEqual(1, fades.Count, "taken once");
        });
    }

    [TestMethod]
    public void The_loop_and_state_actions_are_admitted_only_while_a_use_host_answers()
    {
        WithContent(content =>
        {
            var loop = content.Script(804).Program!;
            Assert.IsTrue(ScrAdmission.Admit(loop, AreaScriptHost.TalkAdmission).IsAdmitted, "the talk set holds a loop");
            Assert.AreEqual(ScrCatalogue.Action.LoopFor, ScrAdmission.Admit(loop, AreaScriptHost.Admission).Refusal?.Type, "the bare set does not");
            using var talk = Create(content, 800, useHost: false);
            Assert.AreSame(AreaScriptHost.Admission, talk.Host.RunAdmission);
            Assert.AreEqual(ScrCatalogue.Action.ChangeScript, talk.Run().FirstFailure()?.Type);
        });
    }

    // ARC-SCRIPT-4369 (ledger IAT16, NSC1): a dialog run's kill applies at its line, between the flags around it, through the use host's path; the run leaves nothing collected for Apply.
    private static ScrRunResult RunAtLine(Talk talk, out AreaScriptHost.TalkRun? atLine) =>
        ScrDispatcher.RunObject(new(ScrPoint.Dialog, talk.Host.Object(talk.Speaker), talk.Host.Pc, null), talk.Host, talk.Host.RunOptions(talk.Host.RunAdmission, out atLine));

    [TestMethod]
    public void A_dialog_run_s_kill_applies_at_its_line_between_the_flags_around_it()
    {
        WithContent(content =>
        {
            Talk? talk = null;
            var seen = new List<(bool, bool)>();
            talk = Create(content, 960, tune: w => w with { Kill = _ => { seen.Add((talk!.Host.GlobalFlag(AreaFlag), talk.Host.GlobalFlag(AreaFlag + 1))); return true; } });
            using var _ = talk;
            var run = RunAtLine(talk, out var atLine);
            Assert.IsNotNull(atLine);
            CollectionAssert.AreEqual(new[] { (true, false) }, seen, "at the kill's line the first flag was written and the second was not");
            Assert.AreEqual(0, run.Effects.ObjectStates.Count, "the kill applied at its line, not collected");
            Assert.IsTrue(talk.Host.Apply(run.Effects, atLine), talk.Host.LastRejection);
            Assert.AreEqual(1, seen.Count, "the finish does not kill again");
            Assert.IsTrue(talk.Host.GlobalFlag(AreaFlag + 1));
        });
    }

    [TestMethod]
    public void A_dialog_run_s_kill_that_failed_at_its_line_refuses_the_run_and_the_flag_after_it_is_not_written()
    {
        WithContent(content =>
        {
            var kills = 0;
            using var talk = Create(content, 960, tune: w => w with { Kill = _ => { kills++; return false; } });
            var run = RunAtLine(talk, out var atLine);
            Assert.IsFalse(talk.Host.Apply(run.Effects, atLine));
            Assert.AreEqual(1, kills, "the kill is not repeated by the finish");
            Assert.IsTrue(talk.Host.GlobalFlag(AreaFlag), "the flag before the kill stays applied");
            Assert.IsFalse(talk.Host.GlobalFlag(AreaFlag + 1), "the flag after a failed kill is not written");
        });
    }

    // Exe read (ARC-SCRIPT-4369): the dialog action only starts the dialog, which refuses a destroyed, off or dead NPC silently; the earlier effects of the run stay (the host's dialog start asks the can-speak rule).
    [TestMethod]
    public void A_dialog_action_after_a_kill_of_its_speaker_leaves_the_kill_applied_and_the_run_applied()
    {
        WithContent(content =>
        {
            var kills = 0;
            using var talk = Create(content, 961, tune: w => w with { Kill = _ => { kills++; return true; } });
            var run = RunAtLine(talk, out var atLine);
            Assert.IsNotNull(run.Effects.Dialog, "the dialog action is collected for the host's dialog start");
            Assert.AreEqual(1, kills);
            Assert.IsTrue(talk.Host.Apply(run.Effects, atLine), talk.Host.LastRejection);
            Assert.AreEqual(1, kills);
        });
    }

    // ARC-SCRIPT-4369 (IAD4): a run refused after something applied at its line stores its own slot, or the next run would apply the same effects again.
    [TestMethod]
    public void A_dialog_run_refused_after_a_line_applied_stores_its_own_slot()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 962, tune: w => w with { Kill = _ => false });
            var run = RunAtLine(talk, out var atLine);
            var attachee = talk.Host.Object(talk.Speaker);
            Assert.IsFalse(talk.Host.Apply(run.Effects, atLine));
            Assert.AreEqual(1L << 3, talk.Host.Slot(attachee, ScrPoint.Dialog)!.Value.LocalFlags & (1L << 3), "the local flag the run set before the failed kill is stored");
        });
    }

    // ARC-SCRIPT-4369 (review): a run that ends before Apply (a changed file, a dialog NPC no speaker here, a cancel) stores its own slot once something applied at its line and ends its scope (driven through Abandon directly).
    [TestMethod]
    public void A_dialog_run_abandoned_before_apply_stores_its_own_slot_once()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 962, tune: w => w with { Kill = _ => true });
            var run = RunAtLine(talk, out var atLine);
            var attachee = talk.Host.Object(talk.Speaker);
            talk.Host.Abandon(atLine, run.Effects);
            Assert.AreEqual(1L << 3, talk.Host.Slot(attachee, ScrPoint.Dialog)!.Value.LocalFlags & (1L << 3), "the local flag the run set before the kill is stored");
            Assert.IsTrue(atLine!.Closed);
        });
    }

    // ARC-SCRIPT-4461 (ledger IAT26): a talk run a call ended (an unreadable callee, the call bound) collects no effects and is no failure, but what applied at its lines stands and so does the slot it had reached.
    [TestMethod]
    [DataRow(963, ScrStop.UnreadableScript)]
    [DataRow(965, ScrStop.CallDepth)]
    public void A_dialog_run_a_call_ended_keeps_its_own_slot_through_apply(int dialog, ScrStop stop)
    {
        WithContent(content =>
        {
            var kills = 0;
            using var talk = Create(content, dialog, tune: w => w with { Kill = _ => { kills++; return true; } });
            // the default call depth (16): ARC-SCRIPT-4475 shrank the nested run's frames, which at this depth overflowed the Debug test host's stack
            var options = talk.Host.RunOptions(talk.Host.RunAdmission, out var atLine);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Dialog, talk.Host.Object(talk.Speaker), talk.Host.Pc, null), talk.Host, options);
            var attachee = talk.Host.Object(talk.Speaker);
            Assert.AreEqual(stop, run.Stop);
            Assert.AreEqual(dialog == 963 ? 1 : 0, kills, "the kill of 963 applied at its line");
            Assert.IsNotNull(run.StoppedSlot, "the slot the run had reached travels apart from the empty effects");
            Assert.IsNull(run.Effects.Writeback);
            Assert.IsTrue(talk.Host.Apply(run.Effects, atLine, run.StoppedSlot), talk.Host.LastRejection);
            Assert.AreEqual(1L << 3, talk.Host.Slot(attachee, ScrPoint.Dialog)!.Value.LocalFlags & (1L << 3), "the local flag the run set before the call is stored");
        });
    }

    [TestMethod]
    public void A_dialog_run_a_call_ended_and_abandoned_keeps_its_own_slot()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 963, tune: w => w with { Kill = _ => true });
            var run = RunAtLine(talk, out var atLine);
            var attachee = talk.Host.Object(talk.Speaker);
            talk.Host.Abandon(atLine, run.Effects, run.StoppedSlot);
            Assert.AreEqual(1L << 3, talk.Host.Slot(attachee, ScrPoint.Dialog)!.Value.LocalFlags & (1L << 3), "the local flag the run set before the call is stored");
            Assert.IsTrue(atLine!.Closed);
        });
    }

    // A deferred call's run (ScrDispatcher.RunCall, at the use point) gives a slot only with its dialog action, so a call a call ended has no StoppedSlot and nothing to keep: its applied lines stand and the run is no failure.
    [TestMethod]
    public void A_deferred_call_run_a_call_ended_has_no_slot_to_keep_and_its_applied_line_stands()
    {
        WithContent(content =>
        {
            var kills = 0;
            using var talk = Create(content, 963, tune: w => w with { Kill = _ => { kills++; return true; } });
            var attachee = talk.Host.Object(talk.Speaker);
            var run = ScrDispatcher.RunCall(new(963, 0, talk.Host.Pc, attachee), talk.Host, talk.Host.RunOptions(talk.Host.CallAdmission, out var atLine));
            Assert.AreEqual(ScrStop.UnreadableScript, run.Stop);
            Assert.IsNull(run.StoppedSlot);
            Assert.AreEqual(1, kills);
            Assert.IsTrue(talk.Host.Apply(run.Effects, atLine, run.StoppedSlot), talk.Host.LastRejection);
            Assert.AreEqual(1, kills, "the finish does not kill again");
            Assert.IsTrue(atLine!.Closed);
        });
    }

    // ARC-SCRIPT-3915 (slice 3d of epic #3523, ledger TZ50-TZ53): the use host's own runs apply a transform of a placed NPC.
    private static string Entity(Talk talk) => AreaConversationState.EntityId(talk.Speaker.Row);

    [TestMethod]
    public void A_dying_run_transforms_the_npc_and_the_later_actions_name_the_made_critter()
    {
        WithContent(content =>
        {
            var healed = new List<(string, int)>();
            using var talk = Create(content, 800, critter: prototype => prototype == 27368, vitals: _ => new AreaScriptVitals(0, 40, 10, 20, 0), carry: (_, _, _) => true, at: (ScrPoint.Dying, 822),
                tune: world => world with { CreatedRow = _ => Row(2, 800), HealFatigue = (obj, amount) => { healed.Add((obj.Code, amount)); return true; }, ScriptHeal = (victim, amount) => { healed.Add((victim, amount)); return "healed"; } });
            var ran = talk.Use.RunDying(Entity(talk), talk.Use.Pc, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsFalse(AreaUseScriptHost.DyingStops(ran), "the script returns run default");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, Entity(talk)), "the old NPC is destroyed, so the death processing stops");
            var made = talk.Use.LastTransformed!.Entity;
            CollectionAssert.AreEqual(new[] { (made, 100), (made, 124) }, healed);
            Assert.IsTrue(talk.Flag);
            Assert.AreEqual(822, talk.Use.Slot(talk.Host.Object(talk.Speaker), ScrPoint.Dying)!.Value.Script, "the write-back to the destroyed old object is not kept");
            Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
        });
        WithContent(content =>
        {
            var acted = new List<string>();
            using var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), at: (ScrPoint.Dying, 823),
                tune: world => world with { CreatedRow = _ => Row(2, 800), ScriptProne = npc => { acted.Add("prone " + npc); return "lying"; }, CanKill = _ => true, Kill = obj => { acted.Add("kill " + obj.Code); return true; } });
            var ran = talk.Use.RunDying(Entity(talk), null, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var made = talk.Use.LastTransformed!.Entity;
            CollectionAssert.AreEqual(new[] { "prone " + made, "kill " + made }, acted);
        });
        WithContent(content =>
        {
            // A request on the made critter that cannot be planned once it exists is left out and noted; the transform stays.
            var proned = new List<string>();
            using var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), at: (ScrPoint.Dying, 823),
                tune: world => world with { CreatedRow = _ => Row(2, 800), ScriptProne = npc => { proned.Add(npc); return "lying"; } });
            var ran = talk.Use.RunDying(Entity(talk), null, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(1, proned.Count);
            StringAssert.Contains(ran.Detail, "left out on the made critter: kill of");
        });
    }

    // ARC-SCRIPT-3941 (slice 3e of epic #3523, ledger TZ51): a created critter (oid:critter:n) is transformed as a placed NPC is; its destroy is the session's removal of it.
    private static (Talk Talk, string Entity, AreaObjectRecord Row) CreatedCritter(ScriptContent content, (int Point, int Script) at, Func<AreaScriptWorld, AreaScriptWorld>? tune = null)
    {
        var rows = new Dictionary<string, AreaObjectRecord>(StringComparer.Ordinal);
        var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0),
            tune: world => { var made = world with { CreatedRow = entity => rows.GetValueOrDefault(entity) ?? Row(2, 800), CritterCell = obj => rows.ContainsKey(obj.Code) ? new(14, 20) : null }; return tune?.Invoke(made) ?? made; });
        var critter = talk.Session.CreateObject(talk.Session.Version, SessionCreatedKind.Critter, 27408, new(Map), new(14, 20)).Object!;
        rows[critter.Entity] = Row(3, 800, at: at) with { Key = new("created", Map, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(critter.Entity), 0) };
        Assert.AreEqual(critter.Entity, AreaUseScriptHost.EntityId(rows[critter.Entity]));
        return (talk, critter.Entity, rows[critter.Entity]);
    }

    [TestMethod]
    [DataRow(ScrPoint.Dying)]
    [DataRow(ScrPoint.EnterCombat)]
    [DataRow(ScrPoint.ExitCombat)]
    [DataRow(ScrPoint.TakingDamage)]
    [DataRow(ScrPoint.Heartbeat)]
    public void A_use_host_run_transforms_a_created_critter(int point)
    {
        WithContent(content =>
        {
            var ended = new List<string>();
            var (talk, entity, row) = CreatedCritter(content, (point, 826), world => world with { ObjectDestroyed = obj => ended.Add(obj.Code) });
            using var owned = talk;
            var rules = talk.Session.Rules.Scripts;
            var ran = point switch
            {
                ScrPoint.Dying => talk.Use.RunDying(entity, talk.Use.Pc, rules),
                ScrPoint.TakingDamage => talk.Use.RunTakingDamage(entity, talk.Use.Pc, rules),
                ScrPoint.Heartbeat => talk.Use.RunHeartbeat(row, point, rules),
                _ => talk.Use.RunDangerPoint(point, entity, talk.Use.Pc, rules),
            };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var made = talk.Use.LastTransformed!.Entity;
            Assert.AreNotEqual(entity, made);
            Assert.IsNull(talk.Session.QueryCreatedObject(entity), "the old critter is removed");
            Assert.AreEqual(27388, talk.Session.QueryCreatedObject(made)!.Prototype);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, entity));
            CollectionAssert.AreEqual(new[] { entity }, ended, "its goal and spell runs are ended");
            if (point == ScrPoint.TakingDamage)
            {
                Assert.IsFalse(AreaUseScriptHost.TakingDamageVetoes(ran), "the script runs the default");
                Assert.IsTrue(talk.Use.TakingDamageStops(ran, entity), "the victim takes none of the pending damage");
            }
            using var restored = ConversationSessionFixture.SaveAndLoad(talk.Session);
            Assert.IsNull(restored.QueryCreatedObject(entity));
            Assert.IsNotNull(restored.QueryCreatedObject(made));
        });
    }

    // Ledger ARC-SCRIPT-6633 (0x447220 case 0x28, 0x43CCA0, 0x4B4390): the next damages of the blow ask the script of the critter that is gone. The map forgets the row of a critter the session removed, as the game's does.
    [TestMethod]
    [DataRow(RuleMode.Original, 3)]
    [DataRow(RuleMode.Steamwoven, 1)]
    public void A_gone_critter_asked_again_by_the_same_blow_makes_one_more_critter_in_original_only(RuleMode mode, int critters)
    {
        WithContent(content =>
        {
            var (ended, made, shares) = (new List<string>(), new List<string>(), new List<(string, int, int)>());
            Talk? known = null;
            AreaUseScriptHost? host = null;
            var (talk, entity, _) = CreatedCritter(content, (ScrPoint.TakingDamage, 826), world => world with
            {
                CreatedRow = code => known is null || known.Session.QueryCreatedObject(code) is not null ? world.CreatedRow(code) : null,
                CritterCell = _ => null, Vitals = code => known!.Session.QueryCreatedObject(code) is null ? null : new AreaScriptVitals(10, 40, 15, 20, 0), NpcFacing = code => known!.Session.QueryCreatedObject(code) is null ? null : NeighborDirection.XPlusYMinus,
                ObjectDestroyed = obj => ended.Add(obj.Code), CritterMade = made.Add, CarryVitals = (code, hitPoints, fatigue) => { shares.Add((code, hitPoints, fatigue)); return true; },
                ScriptDamage = (_, _, _, _) => "damaged", ScriptDamageAsk = code => { host!.RunTakingDamage(code, null, known!.Session.Rules.Scripts); return true; },
            });
            using var owned = talk;
            (known, host) = (talk, talk.Use);
            talk.Session.SelectRules(mode);
            var rules = talk.Session.Rules.Scripts;
            var first = host.RunTakingDamage(entity, null, rules);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, first.Outcome, first.Detail);
            var cell = talk.Session.QueryCreatedObject(made.Single())!.Cell;

            host.ApplyScriptDamage(new(ScrObjectStateChange.Damage, new(Map, entity), 5));   // the hit script's next damage
            var blow = host.RunTakingDamage(entity, host.Pc, rules);                          // the blow's own

            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, blow.Outcome, blow.Detail);
            Assert.AreEqual(mode == RuleMode.Original, host.TakingDamageStops(blow, entity), "Steamwoven runs no script for it");
            Assert.AreEqual(critters, made.Distinct().Count());
            foreach (var one in made)
            {
                Assert.AreEqual((27388, cell), (talk.Session.QueryCreatedObject(one)!.Prototype, talk.Session.QueryCreatedObject(one)!.Cell), "all on the old tile");
                Assert.AreEqual(NeighborDirection.XPlusYMinus, talk.Session.QueryNpcPlace(one)?.Facing);
            }
            CollectionAssert.AreEqual(made.Select(one => (one, 25, 75)).ToArray(), shares, "each with the old shares");
            CollectionAssert.AreEqual(new[] { entity }, ended, "the destroy happens once");
        });
    }

    // ARC-SCRIPT-3941: a script destroy (68) of a created critter removes it from the session, not only a map change (installed: 1525, 1338).
    [TestMethod]
    public void A_created_critter_that_destroys_itself_is_removed_from_the_session()
    {
        WithContent(content =>
        {
            var ended = new List<string>();
            var (talk, entity, row) = CreatedCritter(content, (ScrPoint.FirstHeartbeat, 827), world => world with { ObjectDestroyed = obj => ended.Add(obj.Code) });
            using var owned = talk;
            var ran = talk.Use.RunHeartbeat(row, ScrPoint.FirstHeartbeat, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsNull(talk.Session.QueryCreatedObject(entity));
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, entity));
            CollectionAssert.AreEqual(new[] { entity }, ended);
            using var restored = ConversationSessionFixture.SaveAndLoad(talk.Session);
            Assert.IsNull(restored.QueryCreatedObject(entity));
        });
    }

    // ARC-SCRIPT-3941: the destroy a deferred call makes (installed: 1525's first heartbeat calls its line 3 later) goes through the talk host's apply.
    [TestMethod]
    public void A_deferred_call_that_destroys_a_created_critter_removes_it()
    {
        WithContent(content =>
        {
            var (talk, entity, _) = CreatedCritter(content, (ScrPoint.Heartbeat, 827));
            using var owned = talk;
            var run = ScrDispatcher.RunCall(new(827, 0, talk.Host.Pc, new ScrObjectRef(Map, entity)), talk.Host,
                new() { Rules = talk.Session.Rules.Scripts, Admission = talk.Host.CallAdmission });
            Assert.AreEqual(ScrOutcome.RunDefault, run.Outcome, run.FirstFailure()?.ToString());
            Assert.AreEqual(0, run.LineFailures.Count);
            Assert.IsTrue(talk.Host.Apply(run.Effects), talk.Host.LastRejection);
            Assert.IsNull(talk.Session.QueryCreatedObject(entity));
        });
    }

    [TestMethod]
    public void A_placed_npc_its_taking_damage_script_transforms_takes_none_of_the_damage()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), at: (ScrPoint.TakingDamage, 826),
                tune: world => world with { CreatedRow = _ => Row(2, 800) });
            var ran = talk.Use.RunTakingDamage(Entity(talk), null, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(talk.Use.TakingDamageStops(ran, Entity(talk)));
        });
    }

    [TestMethod]
    public void A_combat_run_applies_the_transform_then_the_requests_that_name_the_made_critter()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), at: (ScrPoint.EnterCombat, 805));
            var ran = talk.Use.RunDangerPoint(ScrPoint.EnterCombat, Entity(talk), talk.Use.Pc, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var made = talk.Use.LastTransformed!.Entity;
            Assert.IsTrue(AreaUseScriptHost.Destroyed(talk.Session, Map, Entity(talk)));
            Assert.AreEqual(made, talk.Use.TakeEyeCandies().Single().Object.Code, "the eye candy is on the made critter");
            Assert.AreEqual(made, talk.Session.QueryScriptCalls().Single().Call.Attachee?.Entity, "the call in names the made critter");
            Assert.IsFalse(ran.Detail.Contains("left out", StringComparison.Ordinal), ran.Detail);
        });
    }

    [TestMethod]
    public void An_npc_its_destroy_script_keeps_takes_the_run_s_write_back_and_the_host_is_told_the_made_critter()
    {
        WithContent(content =>
        {
            var told = new List<string>();
            using var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), destroyScript: 4004, at: (ScrPoint.Dying, 822),
                tune: world => world with { CreatedRow = _ => Row(2, 800), HealFatigue = (_, _) => true, ScriptHeal = (_, _) => "healed", TransformMade = told.Add });
            var ran = talk.Use.RunDying(Entity(talk), null, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, Entity(talk)), "the destroy script returned 0: the old NPC stays (F6)");
            CollectionAssert.AreEqual(new[] { talk.Use.LastTransformed!.Entity }, told);
            Assert.AreEqual(0, talk.Use.Slot(talk.Host.Object(talk.Speaker), ScrPoint.Dying)?.Script ?? 0, "remove this script is stored on the old NPC, which still stands (TZ1)");
        });
    }

    [TestMethod]
    public void A_destroy_script_that_transforms_its_own_object_does_not_recurse()
    {
        WithContent(content =>
        {
            using var talk = Create(content, 800, critter: prototype => true, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), destroyScript: 825, at: (ScrPoint.EnterCombat, 801));
            var ran = talk.Use.RunDangerPoint(ScrPoint.EnterCombat, Entity(talk), talk.Use.Pc, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.IsNull(talk.Use.LastTransformed);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, Entity(talk)));
            Assert.AreEqual(0, talk.Session.QueryCreatedObjects(new SessionMapId(Map)).Count, "every made critter went again");
        });
    }

    [TestMethod]
    public void A_transform_the_use_host_cannot_make_leaves_the_run_unapplied_from_the_transform_on()
    {
        void Refused(ScriptContent content, int script, string reason, int type = 16, Func<int, bool>? critter = null)
        {
            using var talk = Create(content, 800, critter: critter, vitals: _ => new AreaScriptVitals(40, 40, 20, 20, 0), type: type, at: (ScrPoint.EnterCombat, script));
            var ran = talk.Use.RunDangerPoint(ScrPoint.EnterCombat, Entity(talk), talk.Use.Pc, talk.Session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, reason);
            Assert.AreEqual(script != 808, talk.Flag, "a flag line before the transform applied at its line (ARC-SCRIPT-4370; 808 has none)");
            Assert.IsNull(talk.Use.LastTransformed);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(talk.Session, Map, Entity(talk)));
        }
        WithContent(content =>
        {
            Refused(content, 801, "no critter prototype");
            Refused(content, 801, "only an NPC of the shown map", type: 14, critter: _ => true);
            Refused(content, 824, "a second transform", critter: _ => true);
            Refused(content, 808, "a dialog action together with a transform", critter: _ => true);
        });
    }

    private sealed class TalkOpenMap : Arcanum.Simulation.Items.IDropMap
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        public Arcanum.Simulation.Items.DropPath Path(CellCoord from, CellCoord to, Arcanum.Simulation.Items.DropOwner who)
        {
            var steps = new List<int>();
            for (var at = from; at != to; at = Step(at, steps[^1])!.Value) steps.Add(Array.IndexOf(Offsets, (Math.Sign(to.X - at.X), Math.Sign(to.Y - at.Y))));
            return new(steps.Count, 0, steps);
        }
        public bool HasCritter(CellCoord cell) => false;
    }
}
