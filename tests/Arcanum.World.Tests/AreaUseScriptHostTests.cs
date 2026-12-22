using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-015: the viewer's use-script host over an invented content stack and map (no original data): use
/// slots from any row of the shown map, the S4 guards from the session, the teleport of the player, and the use slot written
/// back as map changes.</summary>
[TestClass]
public sealed class AreaUseScriptHostTests
{
    private const byte Triggerer = 0, Attachee = 1, Number = 3;

    private static AreaObjectKey Key(int index, int map = 1) => new(new string('a', 64), map, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;

    // A row with a use slot (point 1: local flags, counters, script) and a name number; spell flags when given.
    private static AreaObjectRecord Row(int index, int type, int script, int name, uint spellFlags = 0, int map = 1) => Row(Key(index, map), type, script, name, spellFlags);

    private static AreaObjectRecord Row(AreaObjectKey key, int type, int script, int name, uint spellFlags = 0, int point = ScrPoint.Use)
    {
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(point, [0, 0, script])], null),
            new(21, AreaPresence.Value, AreaValueOrigin.Instance, name, [], null),
            new(19, AreaPresence.Value, AreaValueOrigin.Instance, spellFlags, [], null),
        };
        return new(key, 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + key.SourceIndex, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], fields, true, true, true);
    }

    private static SessionItemFacts Facts(int name, int location = 0) => new(new(SessionItemType.Armor, 4000 + name, name, 100 + name), 5, 0, location, null, []);

    // A gate (scenery, 700..706 by test), a ground item named 50, and an NPC holding an item named 70 in its weapon location.
    private static AreaObjectRecord Gate(int script, uint spellFlags = 0) => Row(0, 3, script, 3000, spellFlags);
    private static AreaInventoryMap Inventory() => new(1,
        new([new(Entity(9), SessionHolderKind.Npc, false, false, [], [Entity(5)])],
            [new SessionSeedItem(Entity(4), Facts(50), new CellCoord(14, 20)), new SessionSeedItem(Entity(5), Facts(70, 1004), null)]),
        new[] { Row(4, 7, 0, 50), Row(5, 7, 0, 70), Row(9, 16, 0, 9000) }.ToDictionary(row => Entity(row.Key.SourceIndex)));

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

    private static readonly Clause Skip = new(ScrCatalogue.Action.ReturnSkipDefault);
    private static Clause TeleportPc(int map) => new(ScrCatalogue.Action.Teleport, (Triggerer, 0), N(map), N(5), N(6));

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-015-");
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
            // 700: holding an item named 50 opens the way; otherwise a line is printed. The local flag 3 is set either way.
            Write("scr/00700gate.scr", Program(If(new(ScrCatalogue.Condition.HasItemNamed, (Triggerer, 0), N(50)), TeleportPc(5076), new(ScrCatalogue.Action.PrintLine, N(1), N(6))),
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(3))), Do(Skip)));
            Write("dlg/00700gate.dlg", Encoding.Latin1.GetBytes("{1}{It is locked.}{}{}{}{}{}"));
            // 701: the PC's quest 1012 in state 2 (accepted) opens the way; the gate (another object) asks the quest's global state.
            Write("scr/00701quest.scr", Program(If(new(ScrCatalogue.Condition.PcQuestState, (Triggerer, 0), N(1012), N(2)), TeleportPc(4998), new(0)),
                If(new(ScrCatalogue.Condition.PcQuestState, (Attachee, 0), N(1012), N(2)), new(ScrCatalogue.Action.SetGlobalFlag, N(8)), new(0)), Do(Skip)));
            // 702: the gate is named 3000 and not mind-controlled.
            Write("scr/00702named.scr", Program(If(new(ScrCatalogue.Condition.IsNamed, (Attachee, 0), N(3000)), TeleportPc(5076), Skip), Do(Skip)));
            // 703: the gate's teleport, which the viewer does not model.
            Write("scr/00703other.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Attachee, 0), N(5076), N(5), N(6))), Do(Skip)));
            // 760: two printed lines of different entry types, then a teleport (ARC-DEV-309).
            Write("scr/00760print.scr", Program(Do(new(ScrCatalogue.Action.PrintLine, N(1), N(6))), Do(new(ScrCatalogue.Action.PrintLine, N(2), N(4))), Do(TeleportPc(5076)), Do(Skip)));
            Write("dlg/00760print.dlg", Encoding.Latin1.GetBytes("{1}{First line.}{}{}{}{}{}{2}{Second line.}{}{}{}{}{}"));
            // 704: a dialog, outside the use set.
            Write("scr/00704talk.scr", Program(Do(new(ScrCatalogue.Action.Dialog, (Attachee, 0), N(1))), Do(Skip)));
            // 705: removes itself after the first use; then has no reputation and a teleport behind it.
            Write("scr/00705once.scr", Program(If(new(ScrCatalogue.Condition.HasReputation, (Triggerer, 0), N(4)), TeleportPc(5076), new(0)),
                Do(new(ScrCatalogue.Action.RemoveThisScript)), Do(Skip)));
            // 706: a tile script that keeps a local flag and teleports the player; 707: a sector script that sets a flag.
            Write("scr/00706tile.scr", Program(Do(new(ScrCatalogue.Action.SetLocalFlag, N(2))), Do(TeleportPc(5076)), Do(Skip)));
            Write("scr/00707sector.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(9))), Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))), Do(Skip)));
            // 740, 741 (ARC-SCRIPT-046): a tile script for the NPC named 9000 that calls 741 with the player as the triggerer and the NPC as
            // the attachee; 741 asks for node 3 of its own DLG (header local flags 0b10, which the NPC's use slot takes).
            Write("scr/00740tile.scr", Program(If(new(ScrCatalogue.Condition.IsNamed, (Triggerer, 0), N(9000)), new(0), new(ScrCatalogue.Action.Goto, N(2))),
                Do(new(ScrCatalogue.Action.CallScript, N(741), N(0), (21, 0), (Triggerer, 0))), Do(Skip)));
            var called = Program(Do(new(ScrCatalogue.Action.Dialog, N(3))), Do(Skip));
            BinaryPrimitives.WriteUInt32LittleEndian(called, 0b10);
            Write("scr/00741called.scr", called);
            // 742, 743 (ARC-WORLD-2358, ledger TT20): the same tile for the NPC named 9000 that first teleports the player (742) or itself (743) and then calls 741: the dialog action ends the run, the player's request stands with it.
            Write("scr/00742player.scr", Program(If(new(ScrCatalogue.Condition.IsNamed, (Triggerer, 0), N(9000)), new(0), new(ScrCatalogue.Action.Goto, N(3))),
                Do(new(ScrCatalogue.Action.Teleport, (21, 0), N(5076), N(5), N(6))), Do(new(ScrCatalogue.Action.CallScript, N(741), N(0), (21, 0), (Triggerer, 0))), Do(Skip)));
            Write("scr/00743self.scr", Program(If(new(ScrCatalogue.Condition.IsNamed, (Triggerer, 0), N(9000)), new(0), new(ScrCatalogue.Action.Goto, N(3))),
                Do(new(ScrCatalogue.Action.Teleport, (Triggerer, 0), N(4998), N(5), N(6))), Do(new(ScrCatalogue.Action.CallScript, N(741), N(0), (21, 0), (Triggerer, 0))), Do(Skip)));
            // 750 (ARC-SCRIPT-052, 1724's and 1779's shape): a tile that stops the NPC named 9000 who steps on it attacking and destroys him.
            Write("scr/00750exit.scr", Program(If(new(ScrCatalogue.Condition.IsNamed, (Triggerer, 0), N(9000)), new(0), new(ScrCatalogue.Action.Goto, N(3))),
                Do(new(ScrCatalogue.Action.StopAttacking, (Triggerer, 0))), Do(new(ScrCatalogue.Action.Destroy, (Triggerer, 0))), Do(Skip)));
            // 751: the same for whoever steps on it; 752: whoever steps on it stops attacking.
            Write("scr/00751any.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (Triggerer, 0))), Do(Skip)));
            Write("scr/00752stop.scr", Program(Do(new(ScrCatalogue.Action.StopAttacking, (Triggerer, 0))), Do(Skip)));
            // 764 (ARC-SCRIPT-3914): get skill 0 of the triggerer into local variable 0, then flag 76 if it is at most 20.
            Write("scr/00764skill.scr", Program(Do(new(ScrCatalogue.Action.GetSkill, N(0), (Triggerer, 0), (2, 0))),
                If(new(ScrCatalogue.Condition.LessOrEqual, (2, 0), N(20)), new(ScrCatalogue.Action.SetGlobalFlag, N(76)), new(0)), Do(Skip)));
            // 765, 766 (ARC-SCRIPT-3914): a scenery's use that calls 766 for the NPC named 9000 near it; 766 asks for a conversation. 767: a flag, then a conversation of the PC with the attachee.
            Write("scr/00765calltalk.scr", Program(Do(new(ScrCatalogue.Action.LoopFor, (8, 0))),
                If(new(ScrCatalogue.Condition.IsNamed, (10, 0), N(9000)), new(ScrCatalogue.Action.CallScript, N(766), N(0), (Triggerer, 0), (10, 0)), new(0)),
                Do(new(ScrCatalogue.Action.LoopEnd)), Do(Skip)));
            Write("scr/00766talk.scr", Program(Do(new(ScrCatalogue.Action.Dialog, N(3))), Do(Skip)));
            Write("scr/00767bedtalk.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(77))), Do(new(ScrCatalogue.Action.Dialog, N(3))), Do(Skip)));
            // 753: action 116 (stop spell eye candy), which the interpreter lacks.
            Write("scr/00753lacks.scr", Program(Do(new(116)), Do(Skip)));
            // 770..772 (ARC-DEV-157, bug B23 and B20): a tile that reads the triggerer's alignment (19) into the global variable 5; one that reads a stat the session does not hold (8, carry weight); and one that loops over everyone in the vicinity
            // (focus kind 8).
            Write("scr/00770stat.scr", Program(Do(new(ScrCatalogue.Action.GetStat, N(19), (Triggerer, 0), (2, 0))), Do(new(ScrCatalogue.Action.Assign, (1, 5), (2, 0))), Do(Skip)));
            Write("scr/00771unknown.scr", Program(Do(new(ScrCatalogue.Action.GetStat, N(8), (Triggerer, 0), (2, 0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(43))), Do(Skip)));
            Write("scr/00772loop.scr", Program(Do(new(ScrCatalogue.Action.LoopFor, (8, 0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(44))), Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(45))), Do(Skip)));
            // 773, 774 (ARC-DEV-205, bug B22): a sector script that reveals town map 9 twice and sets a flag, as the wreck's 3036 does with its own town map;
            // and one that names a town map outside the session's range before setting a flag.
            Write("scr/00773townmap.scr", Program(Do(new(ScrCatalogue.Action.UnfogTownMap, N(9))), Do(new(ScrCatalogue.Action.UnfogTownMap, N(9))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(46))), Do(Skip)));
            Write("scr/00774townmap.scr", Program(Do(new(ScrCatalogue.Action.UnfogTownMap, N(5000))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(47))), Do(Skip)));
            // 775 (ARC-DEV-298, bug B20): a tile script that floats its DLG line 1 over the PC, as the ghost of Brego's callee (2789) floats the ghost's.
            Write("scr/00775float.scr", Program(Do(new(ScrCatalogue.Action.FloatLine, N(1), (Triggerer, 0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(48))), Do(Skip)));
            Write("dlg/00775float.dlg", Encoding.Latin1.GetBytes("{1}{Help me.}{}{}{7}{}{}"));   // ARC-SCRIPT-3124: condition field 7 = the line's voice number
            // 776 (ARC-SCRIPT-1241): a use script that fades for 12 seconds into movie 3 (track 0, the screen back at once) and sets a flag, as the Vendigroth underground's 2862 plays its movies.
            Write("scr/00776fade.scr", Program(Do(new(ScrCatalogue.Action.Fade, N(12), N(0), N(3), N(0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(49))), Do(Skip)));
            // 783 (ARC-SCRIPT-3561): a use script with a play sound, a play sound on the PC, a scheme request and a fade without a movie that carries sound 2907 (the original gates no sound by point).
            Write("scr/00783sound.scr", Program(Do(new(ScrCatalogue.Action.PlaySound, N(2901))), Do(new(ScrCatalogue.Action.PlaySoundOn, N(2902), (Triggerer, 0))), Do(new(ScrCatalogue.Action.PlaySoundScheme, N(0), N(0))),
                Do(new(ScrCatalogue.Action.Fade, N(0), N(2907), N(0), N(0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(50))), Do(Skip)));
            // 782 (ARC-SCRIPT-1764, NP9, NP10): a tile script that queues issue 5030 behind the head, queues issue 7 at the front, queues 7 again (found, no change) and floats the head issue's headline over the PC
            // (slot 0 is a number the action never reads). The newspaper file holds issue 5000 only (5030 has no message).
            Write("scr/00782news.scr", Program(Do(new(ScrCatalogue.Action.QueueNewspaper, N(5030), N(0))), Do(new(ScrCatalogue.Action.QueueNewspaper, N(7), N(1))), Do(new(ScrCatalogue.Action.QueueNewspaper, N(7), N(0))),
                Do(new(ScrCatalogue.Action.FloatNewspaperHeadline, N(0), (Triggerer, 0))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(70))), Do(Skip)));
            Write("mes/gamenewspaper.mes", Encoding.Latin1.GetBytes("{5000}{30c Big news at the harbour}"));
            // 721, 722 (ARC-SCRIPT-020): an item's use script that sets a flag and runs default, and one that skips default.
            Write("scr/00721use.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(31))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00722stop.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(32))), Do(Skip)));
            // ARC-SCRIPT-2752 (SX3): 723 has the triggerer use its item (the attachee) with pick locks on the extra object, modifier 5, then skips the default (the shape of the installed lockpicks' 29010).
            Write("scr/00723pick.scr", Program(Do(new(ScrCatalogue.Action.UseItemWithSkill, (Triggerer, 0), (Attachee, -1), (12, 0), N(14), N(5))), Do(Skip)));
            Write("scr/00724skill.scr", Program(Do(new(ScrCatalogue.Action.UseItemWithSkill, (Triggerer, 0), (Attachee, -1), (12, 0), N(10), N(0))), Do(Skip)));
            // 720: raises the story state, sets a quest (for the PC and for the gate, which is ignored), marks an area, learns a rumor
            // and adds a reputation (ARC-SCRIPT-019).
            Write("scr/00720story.scr", Program(Do(new(ScrCatalogue.Action.SetStoryState, N(5))), Do(new(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(1016), N(2))),
                Do(new(ScrCatalogue.Action.SetPcQuestState, (Attachee, 0), N(1017), N(2))), Do(new(ScrCatalogue.Action.MarkMapLocation, N(44), (Triggerer, 0))),
                Do(new(ScrCatalogue.Action.SetRumor, N(1100), (Triggerer, 0))), Do(new(ScrCatalogue.Action.AddReputation, (Triggerer, 0), N(1005))), Do(Skip)));
            // 780, 781 (ARC-SCRIPT-1165, E5-c): the story and time commands. 780 sets a global quest state and reads it back, tests daytime, stores the hours since startup, learns and quells a rumor and reads both back, grants a fate
            // point, botches and unbotches a quest, and adds a blessing and a curse and reads one back; 781 only adds a blessing (the host's rule of the effect is the test's).
            Write("scr/00780story.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalQuestState, N(1009), N(4))),
                If(new(ScrCatalogue.Condition.GlobalQuestState, N(1009), N(4)), new(ScrCatalogue.Action.SetGlobalFlag, N(60)), new(0)),
                If(new(ScrCatalogue.Condition.Daytime), new(ScrCatalogue.Action.SetGlobalFlag, N(61)), new(0)),
                Do(new(ScrCatalogue.Action.GetHoursSinceStartup, (1, 6))),
                Do(new(ScrCatalogue.Action.SetRumor, N(1100), (Triggerer, 0))), Do(new(ScrCatalogue.Action.QuellRumor, N(1100), (Triggerer, 0))),
                If(new(ScrCatalogue.Condition.RumorKnown, (Triggerer, 0), N(1100)), new(ScrCatalogue.Action.SetGlobalFlag, N(62)), new(0)),
                If(new(ScrCatalogue.Condition.RumorQuelled, N(1100)), new(ScrCatalogue.Action.SetGlobalFlag, N(63)), new(0)),
                Do(new(ScrCatalogue.Action.GrantFatePoint, (Triggerer, 0))),
                Do(new(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(1013), N(6))), Do(new(ScrCatalogue.Action.SetPcQuestUnbotched, (Triggerer, 0), N(1013))),
                Do(new(ScrCatalogue.Action.AddBlessing, N(52), (Triggerer, 0))), Do(new(ScrCatalogue.Action.AddCurse, N(53), (Triggerer, 0))),
                If(new(ScrCatalogue.Condition.HasBlessing, (Triggerer, 0), N(52)), new(ScrCatalogue.Action.SetGlobalFlag, N(64)), new(0)),
                If(new(ScrCatalogue.Condition.HasCurse, (Triggerer, 0), N(52)), new(ScrCatalogue.Action.SetGlobalFlag, N(65)), new(0)), Do(Skip)));
            Write("scr/00781bless.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(66))), Do(new(ScrCatalogue.Action.AddBlessing, N(54), (Triggerer, 0))), Do(Skip)));
            // 733 (ARC-SCRIPT-4067): pay 300 when the gold covers it, then ask again, then try 300 more and pay the exact rest.
            Write("scr/00733gold.scr", Program(If(new(ScrCatalogue.Condition.HasGold, (Triggerer, 0), N(300)), new(ScrCatalogue.Action.AdjustGold, (Triggerer, 0), N(-300)), new(ScrCatalogue.Action.SetGlobalFlag, N(70))),
                If(new(ScrCatalogue.Condition.HasGold, (Triggerer, 0), N(300)), new(ScrCatalogue.Action.SetGlobalFlag, N(71)), new(0)),
                Do(new(ScrCatalogue.Action.AdjustGold, (Triggerer, 0), N(-300))), Do(new(ScrCatalogue.Action.AdjustGold, (Triggerer, 0), N(-85))), Do(Skip)));
            // 730 (ARC-WORLD-081): the plant generator's core: next to every scenery named 1673 in the PC's vicinity, prototype 10061.
            Write("scr/00730plants.scr", Program(Do(new(ScrCatalogue.Action.AssignObject, (Attachee, 0), (Triggerer, 0))),
                Do(new(ScrCatalogue.Action.LoopFor, (15, 0))),
                If(new(ScrCatalogue.Condition.IsNamed, (10, 0), N(1673)), new(ScrCatalogue.Action.CreateObject, N(10041), (10, 0)), new(0)),
                Do(new(ScrCatalogue.Action.LoopEnd)), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 732 (ARC-SCRIPT-1166, E5-e, PG15): the generator's loop with a loop break at the first marker: a create next to every scenery up to and including the marker, then the lines after the loop end.
            Write("scr/00732break.scr", Program(Do(new(ScrCatalogue.Action.AssignObject, (Attachee, 0), (Triggerer, 0))),
                Do(new(ScrCatalogue.Action.LoopFor, (15, 0))),
                Do(new(ScrCatalogue.Action.CreateObject, N(10041), (10, 0))),
                If(new(ScrCatalogue.Condition.IsNamed, (10, 0), N(1673)), new(ScrCatalogue.Action.LoopBreak), new(0)),
                Do(new(ScrCatalogue.Action.LoopEnd)), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(67))), Do(Skip)));
            // 731 (ARC-DEV-371): create object prototype 20 (a critter of the test world) next to the attachee, then prototype 10 (an item), then the critter again.
            Write("scr/00731critters.scr", Program(Do(new(ScrCatalogue.Action.CreateObject, N(20), (Attachee, 0))), Do(new(ScrCatalogue.Action.CreateObject, N(10041), (Attachee, 0))),
                Do(new(ScrCatalogue.Action.CreateObject, N(20), (Attachee, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 708 (ARC-UI-049): a book for the PC (the triggerer) and a plaque for the gate (not a PC).
            Write("scr/00708read.scr", Program(Do(new(ScrCatalogue.Action.ShowBook, N(1020), (Triggerer, 0))),
                Do(new(ScrCatalogue.Action.ShowPlaque, N(1500), (Attachee, 0))), Do(Skip)));
            // 709..712 (ARC-COMBAT-011): header flags 0x1 (non-magical trap), 0x2 (magical trap), 0x4 (removes itself, no trap), both trap bits.
            foreach (var (number, flags) in new[] { (709, 0x1u), (710, 0x2u), (711, 0x4u), (712, 0x3u) })
            {
                var trap = Program(Do(Skip));
                BinaryPrimitives.WriteUInt32LittleEndian(trap.AsSpan(48), flags);
                Write($"scr/00{number}trap.scr", trap);
            }
            // 790 and 791 (ARC-WORLD-1162): a bed's script that ends skip default, and one that ends run default.
            Write("scr/00790bedskip.scr", Program(Do(Skip)));
            Write("scr/00791bedrun.scr", Program(Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void Adjust_gold_takes_the_heros_gold_when_the_run_applies()
    {
        // ARC-SCRIPT-4067 (MSC9): 385 gold: 300 are paid, 85 are not 300, the second 300 are not covered and take nothing, the exact rest empties the pile.
        WithContent(content =>
        {
            using var session = AreaCombatReadingScriptTests.HeroWithKit();
            var host = new AreaUseScriptHost(session, 1, [], [Inventory()], content, new AreaScriptWorld(() => new CellCoord(12, 22), _ => false, _ => null, () => new OpenMap()));
            var sector = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, new(0, 0), -1, new(0, 0), 0, 0, 733);
            Assert.AreEqual(385, session.QueryGold());
            var run = host.RunPlaced(sector, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, session.QueryGold());
            Assert.IsFalse(GlobalFlag(session, 70));
            Assert.IsFalse(GlobalFlag(session, 71), "the second question reads the gold the run left");
            // Without gold the condition is false and nothing is taken.
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(sector, session.Rules.Scripts).Outcome);
            Assert.IsTrue(GlobalFlag(session, 70));
            Assert.AreEqual(0, session.QueryGold());
        });
    }

    private static bool GlobalFlag(GameSessionOwner session, int flag) =>
        session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new Arcanum.Scripting.GlobalFlags.FlagId(flag))).Value == true;

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent? content, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [Inventory()], content);

    // ARC-SCRIPT-3559: an NPC row with a script at one attachment point.
    private static AreaObjectRecord RowAt(int index, int point, int script) => Row(Key(index), 16, script, 9000, 0, point);

    [TestMethod]
    public void A_pre_dispatch_rejection_at_a_known_slot_records_its_script_and_point()
    {
        // ARC-SCRIPT-3559 (AC1): with no script content, every entry that reads the slot first rejects before the dispatch and
        // the run-time record names the slot's script and point, not script 0 and no point.
        using var session = ConversationSessionFixture.Create();
        var victim = new ScrObjectRef(1, Entity(2));
        var cases = new (string Name, int Point, Func<AreaUseScriptHost, AreaObjectRecord, AreaScriptedUse> Run)[]
        {
            ("CaughtThief", ScrPoint.CaughtThief, (h, r) => h.RunCaughtThief(Entity(2), victim, session.Rules.Scripts)),
            ("WillKos", ScrPoint.WillKos, (h, r) => h.RunWillKos(r, victim, session.Rules.Scripts)),
            ("TakingDamage", ScrPoint.TakingDamage, (h, r) => h.RunTakingDamage(Entity(2), null, session.Rules.Scripts)),
            ("CombatPoint", ScrPoint.Drop, (h, r) => h.RunCombatPoint(ScrPoint.Drop, new(1, Entity(2)), null, null, session.Rules.Scripts)),
            ("LeaderSleeping", ScrPoint.LeaderSleeping, (h, r) => h.RunLeaderSleeping(Entity(2), session.Rules.Scripts)),
            ("Dying", ScrPoint.Dying, (h, r) => h.RunDying(Entity(2), null, session.Rules.Scripts)),
            ("DangerPoint", ScrPoint.EnterCombat, (h, r) => h.RunDangerPoint(ScrPoint.EnterCombat, Entity(2), null, session.Rules.Scripts)),
            ("CombatPassPoint", ScrPoint.StartCombat, (h, r) => h.RunCombatPassPoint(ScrPoint.StartCombat, Entity(2), null, session.Rules.Scripts)),
            ("LeaderKilling", ScrPoint.LeaderKilling, (h, r) => h.RunLeaderKilling(Entity(2), Entity(3), victim, session.Rules.Scripts)),
            ("Unlock", ScrPoint.Unlock, (h, r) => h.RunUnlock(Entity(2), victim, session.Rules.Scripts)),
            ("Raise", ScrPoint.Raise, (h, r) => h.RunRaise(Entity(2), null, session.Rules.Scripts)),
            ("Bust", ScrPoint.Bust, (h, r) => h.RunBust(Entity(2), null, session.Rules.Scripts)),
            ("Destroy", ScrPoint.Destroy, (h, r) => h.RunDestroyPoint(Entity(2), session.Rules.Scripts)),
            ("Examine", ScrPoint.Examine, (h, r) => h.RunExamine(r, session.Rules.Scripts)),
            ("UseScript", ScrPoint.Use, (h, r) => h.RunUseScript(Entity(2), null, null, session.Rules.Scripts)),
        };
        foreach (var (name, point, run) in cases)
        {
            var row = RowAt(2, point, 900 + point);
            var ran = run(Host(session, null, row), row);
            Assert.AreEqual(AreaScriptedUseOutcome.ContentUnavailable, ran.Outcome, name);
            Assert.IsTrue(ScrRefusalRecord.Shared.Entries().Any(e => e.Reason == ran.Detail && e.Script == 900 + point && e.Point == point), name + ": the rejection names its script and point");
        }
    }

    [TestMethod]
    public void A_nesting_refusal_of_a_trap_script_records_its_script_and_point()
    {
        // ARC-SCRIPT-3559 (review): the trap entry reaches its known-slot refusal only through the nesting guard.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var row = RowAt(2, ScrPoint.Use, 700);
            var host = Host(session, content, row);
            var nesting = (ScrNestingPolicy)typeof(AreaUseScriptHost).GetField("_nesting", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(host)!;
            // The use point has no same-object guard: only the depth bound refuses it, so the stack is filled to the bound.
            var held = Enumerable.Range(0, ScrNestingPolicy.MaxDepth).Select(i => nesting.Enter(ScrPoint.Use, "held" + i)).ToList();
            try
            {
                var ran = host.RunTrapScript(row, null, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.Refused, ran.Outcome, ran.Detail);
                Assert.IsTrue(ScrRefusalRecord.Shared.Entries().Any(e => e.Reason == ran.Detail && e.Script == 700 && e.Point == ScrPoint.Use), "the nesting refusal names its script and point");
            }
            finally { for (var i = held.Count - 1; i >= 0; i--) held[i].Dispose(); }
        });
    }

    [TestMethod]
    public void A_use_script_is_a_trap_by_its_header_flags()
    {
        // ARC-COMBAT-011 (0x4BBDD0, OD6): the point-1 script as the session holds it, flags 0x1 or 0x2; no script, a script the
        // content lacks and other flags are none; without content the answer is unknown.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content, Gate(709), Row(1, 3, 710, 3001), Row(2, 3, 711, 3002), Row(3, 3, 0, 3003), Row(6, 3, 799, 3006));
            Assert.AreEqual(true, host.IsTrap(Gate(709)));
            Assert.AreEqual(true, host.IsTrap(Row(1, 3, 710, 3001)));
            Assert.AreEqual(false, host.IsTrap(Row(2, 3, 711, 3002)));
            Assert.AreEqual(false, host.IsTrap(Row(3, 3, 0, 3003)), "no use script");
            Assert.AreEqual(false, host.IsTrap(Row(6, 3, 799, 3006)), "a script the content does not hold");
            Assert.AreEqual(false, host.IsTrap(Gate(700)), "a use script without trap flags");
            Assert.AreEqual(true, host.IsTrap(Row(7, 3, 712, 3007)), "both trap bits");
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new SessionMapId(1),
                MapChangeKey.ForEntity(Entity(1), AreaUseScriptHost.ScriptProperty), 1L << 40).Disposition);
            Assert.AreEqual(false, host.IsTrap(Row(1, 3, 710, 3001)), "a stored number no script can have");
            // The session's script replaces the loaded one (a use script that removed itself, or another written back).
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new SessionMapId(1),
                MapChangeKey.ForEntity(Entity(0), AreaUseScriptHost.ScriptProperty), 0).Disposition);
            Assert.AreEqual(false, host.IsTrap(Gate(709)));
            Assert.IsNull(Host(session, null, Gate(709)).IsTrap(Gate(709)), "no script content");
        });
    }

    [TestMethod]
    public void A_beds_use_script_answers_the_rest_hook_one_refuses_and_a_bed_with_no_script_is_one()
    {
        // ARC-WORLD-1162 (SWB5, 0x57B180 over 0x441980): the answer 1 (run default, and no script on the point) refuses the hero; skip default goes on; a run the host cannot apply decides nothing.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            AreaBedScriptRun Bed(AreaObjectRecord row) => Host(session, content, row).RunBed(row, session.Rules.Scripts);
            var none = Bed(Row(3, 3, 0, 3003));
            Assert.AreEqual(AreaBedAnswer.RunDefault, none.Answer, "a bed with no script on the point: the entry point's run default, so the hero is refused");
            Assert.AreEqual(AreaBedAnswer.SkipDefault, Bed(Row(4, 3, 790, 3004)).Answer, "a script that ends skip default lets him lie down");
            Assert.AreEqual(AreaBedAnswer.RunDefault, Bed(Row(5, 3, 791, 3005)).Answer, "a script that ends run default refuses him");
            Assert.AreEqual(AreaBedAnswer.NotModelled, Bed(Gate(760)).Answer, "a script that teleports from a bed is not applied and answers nothing");
        });
    }

    [TestMethod]
    public void A_run_that_teleports_hands_over_all_its_printed_lines_with_their_types_in_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var gate = Gate(760);
            var ran = Host(session, content, gate).Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { new AreaPrintedLine(6, "First line."), new AreaPrintedLine(4, "Second line.") }, ran.Printed.ToArray());
            CollectionAssert.AreEqual(new[] { "First line.", "Second line." }, ran.Lines.ToArray());
            Assert.AreEqual(2, AreaScriptMessages.Entries(ran.Printed).Count);
        });
    }

    [TestMethod]
    public void A_guard_holds_back_the_teleport_until_the_pc_holds_the_item()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var gate = Gate(700);
            var host = Host(session, content, gate);
            Assert.AreEqual(new ScrSlot(700, 0, 0), host.Slot(new(1, Entity(0)), ScrPoint.Use), "any row of the shown map has its slot");

            var locked = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, locked.Outcome, locked.Detail);
            CollectionAssert.AreEqual(new[] { "It is locked." }, locked.Lines.ToArray());
            // ARC-DEV-309 (B21): the line carries the entry type the script named (6, a transient text of the message window, IS2, PW1, ML2).
            CollectionAssert.AreEqual(new[] { new AreaPrintedLine(6, "It is locked.") }, locked.Printed.ToArray());
            CollectionAssert.AreEqual(new[] { AreaMessageEntry.Text(AreaMessageKind.Hover, "It is locked.") }, AreaScriptMessages.Entries(locked.Printed).ToArray());
            // The use slot's local flag 3 is the session's now; the loaded row is unchanged.
            Assert.AreEqual(new ScrSlot(700, 1u << 3, 0), host.Slot(new(1, Entity(0)), ScrPoint.Use));
            Assert.AreEqual(1L << 3, session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(0), AreaUseScriptHost.LocalFlagsProperty)));

            var inventory = new AreaInventoryHost([Inventory()]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(4)).Disposition);
            var open = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, open.Outcome, open.Detail);
            Assert.AreEqual(new ScrTeleport(host.Pc, 5076, 5, 6), open.Teleport);
            Assert.AreEqual(0, open.Lines.Count);
            Assert.AreEqual(0, open.Printed.Count);
        });
    }

    [TestMethod]
    public void The_quest_guard_reads_the_pc_entry_and_another_objects_global_state()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var gate = Gate(701);
            var host = Host(session, content, gate);
            Assert.AreEqual(0, host.QuestState(host.Pc, 1012), "no entry");
            Assert.AreEqual(0, host.QuestState(host.Pc, 12), "not a quest number");
            var none = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, none.Outcome, none.Detail);
            Assert.IsTrue(host.GlobalFlag(8), "the gate reads the global state: accepted (2) until a PC completes or botches it");

            Assert.AreNotEqual(GameSessionDisposition.Rejected, session.SetQuestState(session.Version, 1012, SessionQuestState.Accepted).Disposition);
            Assert.AreEqual((int)SessionQuestState.Accepted, host.QuestState(host.Pc, 1012));
            Assert.AreEqual((int)session.QueryGlobalQuest(1012), host.QuestState(new(1, Entity(0)), 1012));
            var ran = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(-1, ran.Teleport!.RuntimeMap, "map 4,998: the current map");
        });
    }

    [TestMethod]
    public void Names_holds_and_wielded_items_come_from_rows_and_the_holders_lists()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var inventory = new AreaInventoryHost([Inventory()]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var host = Host(session, content, Gate(702));
            var npc = new ScrObjectRef(1, Entity(9));
            Assert.AreEqual(9000, host.NameOf(npc), "a holder of the inventory rows");
            Assert.AreEqual(3000, host.NameOf(new(1, Entity(0))));
            Assert.AreEqual(0, host.NameOf(host.Pc), "the PC's name number is not modelled");
            Assert.IsTrue(host.HoldsItemNamed(npc, 70));
            Assert.IsFalse(host.HoldsItemNamed(npc, 50));
            Assert.AreEqual(70, host.WieldedItemName(npc, 1004));
            Assert.IsNull(host.WieldedItemName(npc, 1005));
            Assert.IsFalse(host.HasReputation(host.Pc, 4));
            // ARC-WORLD-044: the PC's reputations are the session's; no other object has one (SG5).
            Assert.AreEqual(GameSessionDisposition.Changed, session.AddReputation(session.Version, 1004).Disposition);
            Assert.IsTrue(host.HasReputation(host.Pc, 1004));
            Assert.IsFalse(host.HasReputation(npc, 1004));
            Assert.IsFalse(host.HasReputation(host.Pc, 1005));

            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, host.Run(Gate(702), session.Rules.Scripts).Outcome);
            var controlled = Gate(702, AreaUseScriptHost.MindControlledFlag);
            var held = Host(session, content, controlled);
            Assert.IsTrue(held.IsMindControlled(new(1, Entity(0))));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, held.Run(controlled, session.Rules.Scripts).Outcome, "a mind-controlled object is never named");
        });
    }

    // ARC-SCRIPT-2408 (IV32): the held and wielded item readers follow a script's rename of an item: the item is found by its new number and no longer by the prototype's.
    [TestMethod]
    public void A_renamed_item_is_held_and_wielded_by_its_new_name_and_no_longer_by_the_old_one()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var inventory = new AreaInventoryHost([Inventory()]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var host = Host(session, content, Gate(702));
            var npc = new ScrObjectRef(1, Entity(9));
            Assert.IsTrue(host.HoldsItemNamed(npc, 70));
            Assert.AreEqual(70, host.WieldedItemName(npc, 1004));
            var written = session.ApplyChanges(session.Version, null, [new(new SessionMapId(1), SessionItemName.Key(Entity(5)), 71)]);
            Assert.AreNotEqual(GameSessionDisposition.Rejected, written.Disposition);
            Assert.IsTrue(host.HoldsItemNamed(npc, 71), "found by the renamed number");
            Assert.IsFalse(host.HoldsItemNamed(npc, 70), "no longer by the old one");
            Assert.AreEqual(71, host.WieldedItemName(npc, 1004), "the worn item answers its renamed number");
            Assert.IsTrue(host.HoldsItemNamed(npc, 71) && !host.HoldsItemNamed(npc, 50), "an unrelated number still finds nothing");
        });
    }

    [TestMethod]
    public void A_reading_action_for_the_pc_is_kept_and_one_for_another_viewer_is_not()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content, Gate(708));
            var ran = host.Run(Gate(708), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(2, ran.Run!.Effects.Readings.Count, "the run asked for both");
            CollectionAssert.AreEqual(new[] { new ScrReadingRequest(ScrReadingKind.Book, 1020, new ScrObjectRef(1, AreaScriptHost.PcCode)) },
                host.TakeReadings().ToArray(), "only a player viewer gets the window (WR15)");
            Assert.AreEqual(0, host.TakeReadings().Count, "taken once");
        });
    }

    [TestMethod]
    public void Runs_the_viewer_does_not_model_are_refused_without_changing_the_session()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var before = session.Version;
            var other = Host(session, content, Gate(703)).Run(Gate(703), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, other.Outcome, other.Detail);
            // ARC-SCRIPT-3555: the host's rejection is in the run-time record with the host's reason, the host and the point.
            Assert.IsTrue(ScrRefusalRecord.Shared.Entries().Any(e => e.Kind == ScrRecordKind.EffectsRejected && e.Host == "use-script Run" && e.Reason == other.Detail
                && e.Script == other.Run!.Script && e.Point == ScrPoint.Use), "the effects rejection is recorded");
            var talk = Host(session, content, Gate(704)).Run(Gate(704), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, talk.Outcome);
            StringAssert.Contains(talk.Detail, "script 704");
            Assert.AreEqual(AreaScriptedUseOutcome.ContentUnavailable, Host(session, null, Gate(700)).Run(Gate(700), session.Rules.Scripts).Outcome);
            var elsewhere = Row(0, 3, 700, 3000, map: 2);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, Host(session, content, Gate(700)).Run(elsewhere, session.Rules.Scripts).Outcome);
            Assert.AreEqual(before, session.Version);
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.Teleport));
        });
    }

    [TestMethod]
    public void A_script_that_removes_itself_runs_once()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var gate = Gate(705);
            var host = Host(session, content, gate);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(gate, session.Rules.Scripts).Outcome, "no reputation");
            Assert.AreEqual(0, host.Slot(new(1, Entity(0)), ScrPoint.Use)!.Value.Script);
            var again = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, again.Outcome);
            Assert.AreEqual(ScrStop.NoScript, again.Run!.Stop);
        });
    }

    [TestMethod]
    public void Sector_objects_with_the_one_null_id_digest_keep_their_own_use_slots()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // Two scenery objects of one sector: the same id digest (a null id), told apart by their window ordinals.
            AreaObjectKey Sector(int index) => new(new string('a', 64), 1, AreaSourceKind.Static, 42, index, index * 100L, new string('0', 64), 100);
            var first = Row(Sector(0), 3, 705, 3000);
            var second = Row(Sector(1), 3, 705, 3001);
            Assert.AreEqual("sector:42:0", AreaUseScriptHost.EntityId(first));
            Assert.AreNotEqual(AreaUseScriptHost.EntityId(first), AreaUseScriptHost.EntityId(second));
            Assert.AreEqual(Entity(9), AreaUseScriptHost.EntityId(Row(9, 16, 0, 9000)), "a mobile keeps its own id");
            var host = Host(session, content, first, second);
            Assert.AreEqual(3001, host.NameOf(new(1, AreaUseScriptHost.EntityId(second))));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(first, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, host.Slot(new(1, AreaUseScriptHost.EntityId(first)), ScrPoint.Use)!.Value.Script, "the first removed its script");
            Assert.AreEqual(705, host.Slot(new(1, AreaUseScriptHost.EntityId(second)), ScrPoint.Use)!.Value.Script, "the second keeps its own");
        });
    }

    [TestMethod]
    public void A_teleport_the_caller_cannot_take_leaves_the_use_undone()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var gate = Gate(700);
            var host = Host(session, content, gate);
            var before = session.Version;
            var asked = new List<ScrTeleport>();
            // Without the item: no teleport, so the refusal is never asked and the run applies.
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.Run(gate, session.Rules.Scripts, t => { asked.Add(t); return "NO"; }).Outcome);
            Assert.AreEqual(0, asked.Count);
            Assert.AreNotEqual(before, session.Version);

            var inventory = new AreaInventoryHost([Inventory()]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.AreEqual(GameSessionDisposition.Changed, inventory.PickUp(session, Entity(4)).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
                [new MapChangeEdit(new SessionMapId(1), MapChangeKey.ForEntity(Entity(0), AreaUseScriptHost.LocalFlagsProperty), null)]).Disposition);
            var held = session.Version;
            var refused = host.Run(gate, session.Rules.Scripts, t => { asked.Add(t); return "DESTINATION_NOT_OPENED_IN_MAP_MODE 5076"; });
            Assert.AreEqual((AreaScriptedUseOutcome.TeleportRefused, "DESTINATION_NOT_OPENED_IN_MAP_MODE 5076"), (refused.Outcome, refused.Detail));
            Assert.AreEqual(new ScrTeleport(host.Pc, 5076, 5, 6), asked.Single());
            Assert.AreEqual(held, session.Version, "the local flag 3 is not written back");
        });
    }
    // ARC-WORLD-081: an open map for the create action: every step stays on the map and every path is the straight walk.
    internal sealed class OpenMap : Arcanum.Simulation.Items.IDropMap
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

    // ARC-WORLD-081: a sector script creates the generator's item next to the marker in the PC's vicinity, up to the Steamwoven limit.
    [TestMethod]
    public void A_sector_script_creates_items_next_to_the_marker_in_the_pcs_vicinity_up_to_the_limit()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // The marker (scenery named 1673) at (12, 20); the same marker 11 tiles further is outside the vicinity; a busted one does not count.
            var marker = Row(2, 3, 0, 1673);
            var far = Row(Key(13), 3, 0, 1673) with { WorldX = 23 };
            var busted = Row(3, 3, 0, 1673);
            var herb = new AreaPrototypeItem(new(SessionItemType.Food, 10061, 7001, 10061), 0x1234, new(1));
            var world = new AreaScriptWorld(() => new CellCoord(12, 22), row => row.Key == busted.Key, number => number == 10041 ? herb : null, () => new OpenMap());
            var host = new AreaUseScriptHost(session, 1, [Gate(0), marker, far, busted], [Inventory()], content, world);
            Assert.AreEqual(2, host.SceneryInVicinity(host.Pc).Count, "the gate and the marker; not the far or the busted one");
            var sector = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, new(0, 0), -1, new(0, 0), 0, 0, 730);
            for (var entry = 0; entry < Arcanum.Simulation.Items.CreatedItemRules.Limit + 1; entry++)
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(sector, session.Rules.Scripts).Outcome);
            var created = host.TakeCreations();
            Assert.AreEqual(Arcanum.Simulation.Items.CreatedItemRules.Limit + 1, created.Count);
            Assert.IsTrue(created.Take(Arcanum.Simulation.Items.CreatedItemRules.Limit).All(c => c.Result.Disposition == GameSessionDisposition.Changed && c.Near.Code == AreaUseScriptHost.EntityId(marker)));
            Assert.AreEqual(GameSessionDisposition.NoChange, created[^1].Result.Disposition, "the patch is full under Steamwoven");
            var placed = session.QueryPlacedItems();
            Assert.IsTrue(placed.All(p => p.Source == SessionPlacedSource.Created && p.Kind == herb.Kind && Arcanum.Simulation.Items.CreatedItemRules.Near(new(12, 20), p.Cell)));
            // The session's rule mode decides the limit, not the run's script rules: the original's mode adds one more.
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(sector, GameRules.Original.Scripts).Outcome);
            Assert.AreEqual(Arcanum.Simulation.Items.CreatedItemRules.Limit, session.QueryPlacedItems().Count);
            session.SelectRules(RuleMode.Original);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(sector, session.Rules.Scripts).Outcome);
            Assert.AreEqual(Arcanum.Simulation.Items.CreatedItemRules.Limit + 1, session.QueryPlacedItems().Count);
            // A prototype that is no item leaves the whole run unapplied.
            var noWorld = new AreaUseScriptHost(session, 1, [marker], [Inventory()], content,
                new AreaScriptWorld(() => new CellCoord(12, 22), _ => false, _ => null, () => new OpenMap()));
            var refused = noWorld.RunPlaced(sector, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, refused.Outcome, refused.Detail);
            StringAssert.Contains(refused.Detail, "no item prototype");
        });
    }

    // ARC-SCRIPT-1166 (E5-e, PG15): the sector and heartbeat sets hold loop break; a sector script's loop over the PC's vicinity ends at the first marker and goes on after the loop end, and a use click's set holds it too.
    [TestMethod]
    public void A_loop_break_ends_a_sector_scripts_loop_at_the_first_marker_and_the_run_goes_on_after_the_loop_end()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            foreach (var set in new[] { AreaUseScriptHost.Admission })
                Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.LoopBreak), set.Id);
            Assert.IsFalse(AreaScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.LoopBreak), "the dialog host has no loops");
            var marker = Row(2, 3, 0, 1673);
            var second = Row(3, 3, 0, 1673);
            var herb = new AreaPrototypeItem(new(SessionItemType.Food, 10061, 7001, 10061), 0x1234, new(1));
            var world = new AreaScriptWorld(() => new CellCoord(12, 22), _ => false, number => number == 10041 ? herb : null, () => new OpenMap());
            var host = new AreaUseScriptHost(session, 1, [Gate(0), marker, second], [Inventory()], content, world);
            var list = host.SceneryInVicinity(host.Pc);
            Assert.AreEqual(3, list.Count);
            var firstMarker = list.ToList().FindIndex(o => host.NameOf(o) == 1673);
            var sector = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, new(0, 0), -1, new(0, 0), 0, 0, 732);
            var ran = host.RunPlaced(sector, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var created = host.TakeCreations();
            Assert.AreEqual(firstMarker + 1, created.Count, "a create next to every scenery up to and including the first marker, none after it");
            Assert.IsTrue(created.Count < 3);
            Assert.IsTrue(host.GlobalFlag(67), "the line after the loop end ran");
        });
    }

    // ARC-DEV-371 (E1-c3, PG1): a create object of a critter prototype makes critters in the session, next to the object, in action order with an item between them; each is reported with its entity and cell
    // for the tile notification; a prototype the world does not call a critter leaves the whole run unapplied.
    [TestMethod]
    public void A_create_object_of_a_critter_prototype_makes_critters_next_to_the_object_and_reports_each()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var herb = new AreaPrototypeItem(new(SessionItemType.Food, 10061, 7001, 10061), 0x1234, new(1));
            var world = new AreaScriptWorld(() => new CellCoord(12, 22), _ => false, number => number == 10041 ? herb : null, () => new OpenMap(), Critter: number => number == 20);
            var gate = Gate(731);
            var host = new AreaUseScriptHost(session, 1, [gate], [Inventory()], content, world);
            var ran = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var created = host.TakeCreations();
            CollectionAssert.AreEqual(new string?[] { "oid:critter:1", null, "oid:critter:2" }, created.Select(c => c.Critter).ToArray(), "in action order, the item between the critters");
            Assert.IsTrue(created.All(c => c.Result.Disposition == GameSessionDisposition.Changed));
            var critters = session.QueryCreatedObjects(new SessionMapId(1)).Where(o => o.Kind == SessionCreatedKind.Critter).ToArray();
            Assert.AreEqual(2, critters.Length);
            // The prototype file is the script's number + 20 (PG8); each lies within 3 tiles of the gate and is the one the report names.
            Assert.IsTrue(critters.All(c => c.Prototype == 40 && Math.Abs(c.Cell.X - 10) <= 3 && Math.Abs(c.Cell.Y - 20) <= 3));
            CollectionAssert.AreEqual(critters.Select(c => (CellCoord?)c.Cell).ToArray(), created.Where(c => c.Critter is not null).Select(c => c.Cell).ToArray());
            // The encounter flag the action writes on a created type 16 object and on nothing else.
            Assert.IsTrue(critters.All(c => session.QueryObjectFlags(c.Entity).CritterSet == SessionCreatedObject.EncounterCritterFlag));
            Assert.AreEqual(1, session.QueryPlacedItems().Count, "the item between them is a ground item");

            // A prototype the world calls no critter and no item leaves the run unapplied, with nothing made.
            var before = session.Version;
            var noCritters = new AreaUseScriptHost(session, 1, [gate], [Inventory()], content,
                new AreaScriptWorld(() => new CellCoord(12, 22), _ => false, number => number == 10041 ? herb : null, () => new OpenMap(), Critter: _ => false));
            var refused = noCritters.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, refused.Outcome, refused.Detail);
            StringAssert.Contains(refused.Detail, "no item prototype and no critter prototype");
            Assert.AreEqual(before, session.Version);
        });
    }

    // ARC-DEV-205 (bug B22): a sector script's unfog town map is admitted and reveals the town map in the session; a number the session cannot keep is
    // skipped, as the original skips a town map it holds no info for, and the run's other effects apply.
    [TestMethod]
    public void A_sector_scripts_unfog_town_map_reveals_the_town_map_in_the_session()
    {
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.UnfogTownMap));
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.UnfogTownMap));
        Assert.IsFalse(AreaScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.UnfogTownMap), "no dialog script of the installed data carries it");
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content);
            var sector = new Arcanum.Data.Maps.WorldSectorCoordinate(3, 4);
            var entered = host.RunPlaced(new(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, sector, -1, new(192, 256), 0, 0, 773), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, entered.Outcome, entered.Detail);
            CollectionAssert.AreEqual(new[] { 9, 9 }, entered.Run!.Effects.TownMaps.ToArray());
            CollectionAssert.AreEqual(new[] { 9 }, session.QueryRevealedTownMaps().ToArray(), "revealed once");
            Assert.IsTrue(host.GlobalFlag(46));

            var skipped = host.RunPlaced(new(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, sector, -1, new(192, 256), 0, 0, 774), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, skipped.Outcome, skipped.Detail);
            CollectionAssert.AreEqual(new[] { 9 }, session.QueryRevealedTownMaps().ToArray());
            Assert.IsTrue(host.GlobalFlag(47), "the run's other effects apply");
        });
    }

    // ARC-SCRIPT-1241 (MV5): a use script's fade jumps the game clock and hands its movie to the viewer; the run's other effects apply.
    [TestMethod]
    public void A_use_scripts_fade_jumps_the_game_clock_and_hands_its_movie_to_the_viewer()
    {
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.Fade));
        Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.Fade), "tile, sector and event scripts");
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content, Gate(776));
            var before = session.QueryClockSnapshot().GameTimestampMs;
            var ran = host.Run(Gate(776), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, ran.Run!.Effects.Fades.Count, "ARC-SCRIPT-4370: the fade applied at its line, none is collected");
            Assert.AreEqual(before + 12_000, session.QueryClockSnapshot().GameTimestampMs);
            CollectionAssert.AreEqual(new[] { new AreaScriptFade(12_000, 3, 0, 0, 0) }, host.TakeFades().ToArray());
            Assert.AreEqual(0, host.TakeFades().Count, "taken once");
            Assert.AreEqual(1, host.TakeFadeClears(), "ARC-UI-2034 (TB16): the fade empties the speech bubbles");
            Assert.AreEqual(0, host.TakeFadeClears(), "taken once");
            Assert.IsTrue(host.GlobalFlag(49), "the run's other effects apply");
        });
    }

    // ARC-SCRIPT-3561: the use host keeps the effect sounds as the dialog host does (sound, sound on, a fade without a movie plays its sound); scheme requests go to the session.
    [TestMethod]
    public void A_use_scripts_effect_sounds_wait_for_the_viewer_like_a_dialog_scripts()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content, Gate(783));
            var ran = host.Run(Gate(783), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var sounds = host.TakeSounds();
            // ARC-SCRIPT-4370: the fade applies at its line and queues its sound then; the sound lines before it stay collected for the finish (as the heartbeat's), so its sound comes first.
            CollectionAssert.AreEqual(new[] { 2907, 2901, 2902 }, sounds.Select(sound => sound.Id).ToArray());
            Assert.AreEqual(0, host.TakeSounds().Count, "taken once");
            Assert.AreEqual(0, host.TakeFades().Count, "a fade with no movie asks for none");
            Assert.AreEqual(1, host.TakeFadeClears());
            Assert.IsTrue(host.GlobalFlag(50), "the run's other effects apply");
        });
    }

    // ARC-SCRIPT-017: tile and sector scripts run for the PC with no attachee; their slot lives on their sector.
    [TestMethod]
    public void Tile_and_sector_scripts_run_for_the_pc_and_keep_their_slot_on_the_sector_by_rule()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var sector = new Arcanum.Data.Maps.WorldSectorCoordinate(3, 4);
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, sector, 70, new(198, 257), 0, 0, 706);
            var own = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, sector, -1, new(192, 256), 0x10, 0, 707);
            Assert.AreEqual(("tile.70.lf", "sector.script"), (AreaUseScriptHost.PlacedProperty(tile, AreaUseScriptHost.PlacedLocalFlagsPart), AreaUseScriptHost.PlacedProperty(own, AreaUseScriptHost.PlacedScriptPart)));
            var host = Host(session, content);

            var stepped = host.RunPlaced(tile, session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.Teleport, new ScrTeleport(host.Pc, 5076, 5, 6)), (stepped.Outcome, stepped.Teleport));
            Assert.AreEqual(new ScrSlot(706, 1u << 2, 0), host.PlacedSlot(tile), "Steamwoven keeps a tile script's own change");
            Assert.AreEqual(1L << 2, session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForSector(sector.Id, "tile.70.lf")));

            using var original = ConversationSessionFixture.Create();
            var plain = Host(original, content);
            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, plain.RunPlaced(tile, GameRules.Original.Scripts).Outcome);
            Assert.AreEqual(new ScrSlot(706, 0, 0), plain.PlacedSlot(tile), "the original stores the unchanged record back (ledger X3)");

            var entered = host.RunPlaced(own, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, entered.Outcome, entered.Detail);
            Assert.IsTrue(host.GlobalFlag(9));
            Assert.AreEqual(new ScrSlot(707, 0x10 | 1u << 1, 0), host.PlacedSlot(own));
            Assert.ThrowsExactly<ArgumentException>(() => host.RunPlaced(tile with { Trigger = Arcanum.Data.Maps.MapTransitionTrigger.Use }, session.Rules.Scripts));
            // The original keeps a sector script's change too (ledger X3 sector).
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, plain.RunPlaced(own, GameRules.Original.Scripts).Outcome);
            Assert.AreEqual(new ScrSlot(707, 0x10 | 1u << 1, 0), plain.PlacedSlot(own));
            // A tile script that removes itself runs once (Steamwoven); the next entry runs default and is silent.
            var once = tile with { Tile = 71, Script = 705 };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(once, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, host.PlacedSlot(once).Script);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrStop.NoScript), (host.RunPlaced(once, session.Rules.Scripts).Outcome, host.RunPlaced(once, session.Rules.Scripts).Run!.Stop));
        });
    }

    // ARC-SCRIPT-046: a tile script runs for an NPC that entered its tile as well (ledger TR3), and a conversation it or a script it calls
    // asks for is handed to the caller with the run's effects applied.
    [TestMethod]
    public void A_tile_script_runs_for_an_npc_and_hands_over_the_conversation_its_callee_asks_for()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 740);
            var host = Host(session, content, Gate(0));
            var npc = new ScrObjectRef(1, Entity(9));

            var ran = host.RunPlaced(tile, session.Rules.Scripts, null, npc);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(new ScrDialogStart(host.Pc, npc, 741, 0, 3) { Point = ScrPoint.Use }, ran.Dialog);
            Assert.AreEqual(new ScrSlot(0, 0b10, 0), host.Slot(npc, ScrPoint.Use), "the NPC's use slot took 741's flags before the conversation (0x447282)");
            Assert.AreEqual(ScrStop.ReturnSkipDefault, ran.Run!.Stop, "the tile script went on after its call");

            // The PC is not named 9000: nothing; a scenery triggerer and a sector script for an NPC are not runs of the original.
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, (ScrDialogStart?)null), (host.RunPlaced(tile, session.Rules.Scripts).Outcome, host.RunPlaced(tile, session.Rules.Scripts).Dialog));
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunPlaced(tile, session.Rules.Scripts, null, new ScrObjectRef(1, AreaUseScriptHost.EntityId(Gate(0)))).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunPlaced(tile, session.Rules.Scripts, null, new ScrObjectRef(2, Entity(9))).Outcome);
            var sector = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry, new(3, 4), -1, new(192, 256), 0, 0, 707);
            Assert.ThrowsExactly<ArgumentException>(() => host.RunPlaced(sector, session.Rules.Scripts, null, npc));
            // A tile script's own dialog has no NPC to talk to (a tile has no attachee): the run applies nothing and counts as refused, so a
            // tile's unconditional teleport still fires.
            var alone = host.RunPlaced(tile with { Tile = 73, Script = 741 }, session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.Refused, (ScrDialogStart?)null), (alone.Outcome, alone.Dialog), alone.Detail);
            StringAssert.Contains(alone.Detail, "no NPC");

            // ARC-SCRIPT-3626 (TZ97): an NPC with no loaded use element gets it made by the write, and the run applies.
            var bare = Row(10, 16, 0, 9000);
            bare = bare with { EffectiveFields = bare.EffectiveFields.Where(f => f.Slot != 31).ToArray() };
            var other = Host(session, content, Gate(0), bare);
            var held = session.Version;
            var unkept = other.RunPlaced(tile, session.Rules.Scripts, null, new ScrObjectRef(1, AreaUseScriptHost.EntityId(bare)));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, unkept.Outcome, unkept.Detail);
            Assert.IsNotNull(unkept.Dialog);
            Assert.AreNotEqual(held, session.Version);
        });
    }

    // ARC-WORLD-2358 (ledger TT20): a tile run that teleports the player and then starts a conversation (the dialog action ends the run, the player's request stands with it) is no longer refused: the outcome is the teleport and the conversation
    // is handed over with it; a teleport of an NPC together with a conversation stays refused (the speaker may be the one that moves).
    [TestMethod]
    public void A_tile_script_that_teleports_the_player_and_starts_a_conversation_hands_over_both()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content, Gate(0));
            var npc = new ScrObjectRef(1, Entity(9));
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 742);

            var asked = new List<ScrTeleport>();
            var ran = host.RunPlaced(tile, session.Rules.Scripts, t => { asked.Add(t); return null; }, npc);
            Assert.AreEqual((AreaScriptedUseOutcome.Teleport, new ScrTeleport(host.Pc, 5076, 5, 6)), (ran.Outcome, ran.Teleport), ran.Detail);
            Assert.AreEqual(new ScrDialogStart(host.Pc, npc, 741, 0, 3) { Point = ScrPoint.Use }, ran.Dialog);
            Assert.AreEqual(asked.Single(), ran.Teleport, "the caller was asked about the teleport before anything applied");
            Assert.AreEqual(new ScrSlot(0, 0b10, 0), host.Slot(npc, ScrPoint.Use), "the conversation's flags were stored as for a tile run without a teleport");

            // A teleport the caller cannot take leaves the whole run unapplied.
            var held = session.Version;
            var refused = host.RunPlaced(tile, session.Rules.Scripts, _ => "NO", npc);
            Assert.AreEqual((AreaScriptedUseOutcome.TeleportRefused, (ScrDialogStart?)null), (refused.Outcome, refused.Dialog), refused.Detail);
            Assert.AreEqual(held, session.Version);

            // A teleport of the NPC itself with the conversation stays refused.
            var self = host.RunPlaced(tile with { Script = 743 }, session.Rules.Scripts, null, npc);
            Assert.IsNull(self.Dialog, self.Detail);
            Assert.AreNotEqual(AreaScriptedUseOutcome.Teleport, self.Outcome, self.Detail);
        });
    }

    // ARC-DEV-328 (B25): a companion carried here from another map runs the tile's script as any NPC does (the original keeps one object wherever it stands): it is
    // named by its home map (rows read from that map's records) and the viewer's live cell for it says it stands on the shown map.
    [TestMethod]
    public void A_tile_script_runs_for_a_companion_carried_from_another_map_only_while_it_stands_here()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 707);
            var guestRow = Row(Key(9, 2), 16, 0, 9000);
            var guest = new ScrObjectRef(2, AreaUseScriptHost.EntityId(guestRow));
            var away = new AreaInventoryMap(2, new([new(AreaUseScriptHost.EntityId(guestRow), SessionHolderKind.Npc, false, false, [], [])], []),
                new Dictionary<string, AreaObjectRecord> { [AreaUseScriptHost.EntityId(guestRow)] = guestRow });
            AreaUseScriptHost With(bool standsHere) => new(session, 1, [Gate(0)], [Inventory(), away], content,
                new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null, CritterCell: obj => standsHere && obj == guest ? new CellCoord(13, 20) : null));

            var ran = With(true).RunPlaced(tile, session.Rules.Scripts, null, guest);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(707, ran.Run!.Script, "the tile's script ran, with the guest as its triggerer");
            // Not carried here (no live cell), or a map whose rows are not held: the run is refused, nothing applies.
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, With(false).RunPlaced(tile, session.Rules.Scripts, null, guest).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, With(true).RunPlaced(tile, session.Rules.Scripts, null, new ScrObjectRef(3, guest.Code)).Outcome);
        });
    }

    // ARC-SCRIPT-2788: a follower recruited from another sector of the shown (main) map has no row in the shown window or the loaded maps' rows; the party's carried body row
    // lets the tile's script run for it, and a refusal names the clause that failed.
    [TestMethod]
    public void A_tile_script_runs_for_a_carried_follower_whose_row_the_shown_window_does_not_hold()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 707);
            var followerRow = Row(20, 16, 0, 9000);
            var follower = new ScrObjectRef(1, AreaUseScriptHost.EntityId(followerRow));
            AreaUseScriptHost With(bool carried) => new(session, 1, [Gate(0)], [Inventory()], content,
                new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null, Companions: () => carried ? [new(follower.Code, followerRow, 1)] : []));

            var ran = With(true).RunPlaced(tile, session.Rules.Scripts, null, follower);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(707, ran.Run!.Script, "the tile's script ran, with the carried follower as its triggerer");

            var refused = With(false).RunPlaced(tile, session.Rules.Scripts, null, follower);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, refused.Outcome);
            StringAssert.Contains(refused.Detail, "no object row", "the refusal names the missing row, not the map");
            var wrongMap = With(true).RunPlaced(tile, session.Rules.Scripts, null, new ScrObjectRef(2, follower.Code));
            StringAssert.Contains(wrongMap.Detail, "no object row");

            // ARC-SCRIPT-3530: the companion's record answers every reader while the party holds it, not only its own tile script's run.
            Assert.IsTrue(With(true).KnowsObject(follower));
            Assert.IsFalse(With(false).KnowsObject(follower));

            // A carried row that is no NPC's is refused by its type; a follower of another map that does not stand here, by the map.
            var thing = Row(21, 3, 0, 9000);
            var thingRef = new ScrObjectRef(1, AreaUseScriptHost.EntityId(thing));
            var typed = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content,
                new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null, Companions: () => [new(thingRef.Code, thing, 1)])).RunPlaced(tile, session.Rules.Scripts, null, thingRef);
            StringAssert.Contains(typed.Detail, "not an NPC");
            var farRow = Row(22, 16, 0, 9000, map: 2);
            var far = new ScrObjectRef(2, AreaUseScriptHost.EntityId(farRow));
            var farRun = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content,
                new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null, Companions: () => [new(far.Code, farRow, 2)])).RunPlaced(tile, session.Rules.Scripts, null, far);
            StringAssert.Contains(farRun.Detail, "does not stand on the shown map");

            // A row the shown window holds wins over the companion record.
            var shownRow = Row(23, 16, 0, 9000);
            var shownRef = new ScrObjectRef(1, AreaUseScriptHost.EntityId(shownRow));
            var other = Row(23, 3, 0, 9000);
            var both = new AreaUseScriptHost(session, 1, [Gate(0), shownRow], [Inventory()], content,
                new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null, Companions: () => [new(shownRef.Code, other, 1)])).RunPlaced(tile, session.Rules.Scripts, null, shownRef);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, both.Outcome, both.Detail);
        });
    }

    // ARC-SCRIPT-052 (TD1–TD3): a tile's stop attacking and destroy of the NPC who steps on it; the destroyed NPC leaves the map's objects.
    [TestMethod]
    public void A_tile_stops_the_npc_who_steps_on_it_attacking_and_destroys_him()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 750);
            var npcRow = Row(9, 16, 0, 9000);
            var stops = new List<SessionPeaceStep>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Stopped: stops.Add);
            var host = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content, world);
            var npc = new ScrObjectRef(1, Entity(9));
            var targets = new AreaObjectTargets(1, [npcRow], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);

            // The PC is not named 9000: nothing.
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(tile, session.Rules.Scripts).Outcome);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(session, 1, Entity(9)));
            var ran = host.RunPlaced(tile, session.Rules.Scripts, null, npc);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { Entity(9) }, stops.Select(s => s.Entity).ToArray(), "the stop's host part ran for the NPC");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, Entity(9)));
            CollectionAssert.AreEqual(new[] { npcRow.Key }, targets.Gone(session).ToArray(), "the view no longer draws or reaches him");
            // TD2: an NPC already destroyed is left as it is.
            var version = session.Version;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunPlaced(tile with { Tile = 74, Script = 751 }, session.Rules.Scripts, null, npc).Outcome);
            Assert.AreEqual(version, session.Version);

            // The PC is not destroyed (not modelled), nor an NPC whose destroy point cannot apply (ARC-SCRIPT-2963: script 760 teleports the PC, which the point run refuses; nothing is destroyed on a guess): nothing applies.
            var held = session.Version;
            var pc = host.RunPlaced(tile with { Tile = 75, Script = 751 }, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, pc.Outcome, pc.Detail);
            var scripted = Row(10, 16, 0, 9000);
            scripted = scripted with { EffectiveFields = scripted.EffectiveFields.Select(f => f.Slot != 31 ? f
                : f with { Elements = [.. f.Elements, new AreaSparseElement(ScrPoint.Destroy, [0, 0, 760])] }).ToArray() };
            var guarded = new AreaUseScriptHost(session, 1, [Gate(0), scripted], [Inventory()], content, world)
                .RunPlaced(tile with { Tile = 76 }, session.Rules.Scripts, null, new ScrObjectRef(1, Entity(10)));
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, guarded.Outcome, guarded.Detail);
            StringAssert.Contains(guarded.Detail, "Destroy of " + Entity(10) + " failed at its line");
            Assert.AreEqual(held, session.Version);
            Assert.IsFalse(AreaUseScriptHost.Destroyed(session, 1, Entity(10)));
        });
    }

    // ARC-DEV-157 (B23, GS1–GS3): a tile script's get stat is the session hero's stat by the original's number (the session tests hold the values); with
    // no hero, for an NPC and for a stat the session does not hold the line fails alone and the run goes on (ARC-SCRIPT-4058).
    [TestMethod]
    public void A_tile_script_that_reads_a_stat_the_host_cannot_answer_fails_that_line_and_goes_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 770);
            var npcRow = Row(9, 16, 0, 9000);
            var host = new AreaUseScriptHost(session, 1, [Gate(0), npcRow], [Inventory()], content);
            var noHero = host.RunPlaced(tile, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, noHero.Outcome, noHero.Detail);
            Assert.IsTrue(noHero.Run!.Unanswered(), "a session without a hero holds no stats");
            var unknown = host.RunPlaced(tile with { Script = 771 }, session.Rules.Scripts);
            Assert.IsTrue(unknown.Run!.Unanswered());
            Assert.IsTrue(host.GlobalFlag(43), "the line after the read runs");
            var byNpc = host.RunPlaced(tile with { Tile = 73 }, session.Rules.Scripts, null, new ScrObjectRef(1, Entity(9)));
            Assert.IsTrue(byNpc.Run!.Unanswered(), "an NPC's stats are not read here");
            Assert.IsNull(host.EffectiveStat(new ScrObjectRef(1, Entity(9)), 5));
            Assert.IsNull(host.EffectiveStat(host.Pc, 8));
            Assert.IsFalse(host.IsDumbByBackground(new ScrObjectRef(1, Entity(9))));
            Assert.IsFalse(host.IsDumbByBackground(host.Pc), "no hero, no dumb background");
        });
    }

    // ARC-SCRIPT-3894 (GS6): get stat of an NPC of the shown map reads the world's stored stats and, for the aptitude, the sector the NPC stands in; no world answer or an NPC of another map is not modelled.
    [TestMethod]
    public void The_use_host_answers_the_stats_of_an_npc_of_the_shown_map_from_the_world()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npcRow = Row(9, 16, 0, 9000);
            var npc = new ScrObjectRef(1, Entity(9));
            var stats = new int[28];
            (stats[0], stats[17], stats[22], stats[26], stats[27]) = (14, 7, 4, 1, 2);
            var target = SessionLifeTarget.Critter(npc.Code, new Arcanum.Simulation.Combat.LifeFacts(), default);
            var asked = new List<CellCoord>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                NpcStats: entity => entity == npc.Code ? new(target, stats) : null, SectorAptitude: cell => { asked.Add(cell); return 3; });
            var host = new AreaUseScriptHost(session, 1, [Gate(0), npcRow], [Inventory()], content, world);
            Assert.AreEqual(7, host.EffectiveStat(npc, 17));
            Assert.AreEqual(4, host.EffectiveStat(npc, 9), "strength 14 - 10");
            Assert.AreEqual(2, host.EffectiveStat(npc, 27));
            Assert.AreEqual(23, host.EffectiveStat(npc, 16), "(50 * 4) / 10 + 3");
            Assert.AreEqual(1, asked.Count);
            Assert.IsNull(host.EffectiveStat(npc, 26));
            Assert.IsNull(host.EffectiveStat(new ScrObjectRef(2, npc.Code), 17));
            Assert.IsNull(new AreaUseScriptHost(session, 1, [Gate(0), npcRow], [Inventory()], content).EffectiveStat(npc, 17));
        });
    }

    // ARC-DEV-157 (B20, TG4): a tile script may loop over everyone in the vicinity; a tile has no attachee, so the list is empty (PG3) and the loop body does not run.
    [TestMethod]
    public void A_tile_script_loops_over_the_vicinity_of_no_attachee_as_an_empty_list()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 772);
            Assert.IsTrue(AreaUseScriptHost.Admission.FocusKinds.Contains(ScrFocusKind.EveryoneInVicinity));
            Assert.IsTrue(AreaUseScriptHost.Admission.FocusKinds.Contains(ScrFocusKind.AnyoneInVicinity));
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.GetStat));
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.GetStat));
            var host = Host(session, content, Gate(0));
            var ran = host.RunPlaced(tile, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsFalse(host.GlobalFlag(44), "the loop body did not run");
            Assert.IsTrue(host.GlobalFlag(45), "the lines after the loop end ran");
        });
    }

    // ARC-DEV-298 (B20): a tile script floats its line over the PC and the host hands it out once (ARC-RENDER-2197: float line is in the use click's set too, for the Vendigroth underground's use script 2862).
    [TestMethod]
    public void A_tile_script_floats_a_line_over_the_pc_and_hands_it_out_once()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 775);
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.FloatLine));
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.FloatLine), "a use click's set holds float line too (ARC-RENDER-2197)");
            var host = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content, new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null));
            var ran = host.RunPlaced(tile, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(48), "the lines after the float ran");
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(host.Pc, "Help me.", host.Pc, (775 << 16) | 7, 775, 1) }, host.TakeFloats().ToArray());
            Assert.AreEqual(0, host.TakeFloats().Count);
        });
    }

    // ARC-SCRIPT-1764 (NP9, NP10): queue newspaper (85) and float newspaper headline (86) are in the use, tile, heartbeat, dying and combat-point sets; a tile script queues by the rule of the original's queue
    // (the head stays, an issue below 5000 already queued changes nothing) and floats the head issue's headline, punctuated, over the PC; the host hands the float out once.
    [TestMethod]
    public void A_tile_script_queues_newspaper_issues_and_floats_the_head_issues_headline()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var tile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 782);
            foreach (var set in new[] { AreaUseScriptHost.Admission })
            {
                Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.QueueNewspaper) && set.Actions.Contains(ScrCatalogue.Action.FloatNewspaperHeadline), set.Id);
                Assert.IsTrue(set.IsSubsetOfBesidesStores(ScrAdmissionSet.Latest), set.Id);
            }
            Assert.AreEqual(SessionNewspaperState.NewGame, session.QueryNewspaper());
            var host = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content, new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null));
            var ran = host.RunPlaced(tile, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(host.GlobalFlag(70), "the lines after the newspaper actions ran");
            var queue = session.QueryNewspaper();
            Assert.AreEqual(7, queue.Count);
            CollectionAssert.AreEqual(new[] { -1, -1, -1, -1, 5000, 7, 5030 }, queue.Entries.Take(7).ToArray(), "the head stays, 7 went in behind it at the front, 5030 queued after the count");
            CollectionAssert.AreEqual(new[] { new AreaScriptFloat(host.Pc, "Big news at the harbour. ", host.Pc) }, host.TakeFloats().ToArray());
            Assert.AreEqual(0, host.TakeFloats().Count);
        });
    }

    // ARC-SCRIPT-052 (TD3): the PC's stop reaches its followers; a stop the session would refuse (an NPC fighting the hero without reaction
    // facts) and a destroy of an NPC destroyed in its map data change nothing.
    [TestMethod]
    public void A_tile_stop_reaches_the_pcs_followers_and_a_stop_or_destroy_that_would_not_apply_changes_nothing()
    {
        WithContent(content =>
        {
            var stopTile = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(3, 4), 72, new(198, 257), 0, 0, 752);
            var npc = new ScrObjectRef(1, Entity(9));
            var stops = new List<SessionPeaceStep>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, Stopped: stops.Add);
            using (var session = ConversationSessionFixture.Create())
            {
                Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Entity(9)).Disposition);
                var ran = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content, world).RunPlaced(stopTile, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
                CollectionAssert.AreEqual(new[] { Entity(9) }, stops.Select(s => s.Entity).ToArray(), "the PC's stop is each follower's");
            }
            stops.Clear();
            using (var session = ConversationSessionFixture.Create())
            {
                // Its focus is a follower of the PC, so the peace is with the hero's side.
                Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Entity(4)).Disposition);
                var focus = session.SetDangerState(session.Version, new SessionDangerRequest { Entity = Entity(9), State = DangerState.CombatFocus, Target = SessionCombatant.Critter(Entity(4)) });
                Assert.AreNotEqual(GameSessionDisposition.Rejected, focus.Disposition, focus.Failure.ToString());
                var held = session.Version;
                var refused = new AreaUseScriptHost(session, 1, [Gate(0)], [Inventory()], content, world).RunPlaced(stopTile, session.Rules.Scripts, null, npc);
                Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, refused.Outcome, refused.Detail);
                StringAssert.Contains(refused.Detail, "reaction facts");
                Assert.AreEqual((held, 0), (session.Version, stops.Count));

                var gone = Row(10, 16, 0, 9000);
                gone = gone with { EffectiveFields = [.. gone.EffectiveFields, new AreaFieldValue(18, AreaPresence.Value, AreaValueOrigin.Instance, 0x1, [], null)] };
                var destroyTile = stopTile with { Script = 751 };
                var again = new AreaUseScriptHost(session, 1, [Gate(0), gone], [Inventory()], content, world).RunPlaced(destroyTile, session.Rules.Scripts, null, new ScrObjectRef(1, Entity(10)));
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, again.Outcome, again.Detail);
                Assert.AreEqual(held, session.Version, "TD2: one destroyed in its map data is left as it is");
            }
        });
    }

    [TestMethod]
    public void Story_actions_change_the_pc_s_story_in_the_session()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var gate = Gate(720);
            var host = Host(session, content, gate);
            var ran = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual((5, SessionQuestState.Accepted), (session.QueryStoryState(), session.QueryQuest(1016)!.Value.State));
            Assert.IsNull(session.QueryQuest(1017), "a request for the gate (not a PC) changes nothing");
            CollectionAssert.AreEqual(new[] { 44 }, session.QueryKnownAreas().ToArray());
            Assert.IsNotNull(session.QueryRumor(1100));
            Assert.IsTrue(session.HeroHasReputation(1005));
            Assert.AreEqual(5, host.StoryState());
        });
    }

    // ARC-SCRIPT-1165 (E5-c, ledger SQ1–SQ12): the story and time commands change the session and read it back inside the run.
    [TestMethod]
    public void Story_and_time_commands_change_the_session_and_the_run_reads_the_changes_back()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var gate = Gate(780);
            var host = Host(session, content, gate);
            host.BlessingEffects = (kind, number) => new SessionEffectDefinition(number, []);
            var fate = session.QueryHeroFate()!.Value.Points;
            var clock = session.QueryClockSnapshot();
            var ran = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(SessionQuestState.Completed, session.QueryGlobalQuest(1009));
            Assert.IsTrue(host.GlobalFlag(60), "the run reads the global quest state it set");
            Assert.AreEqual(clock.IsDay, host.GlobalFlag(61), "daytime is the session's clock");
            Assert.AreEqual((int)(clock.DayIndex * 24 + clock.Hour), session.QueryGlobalVariable(6), "hours since startup");
            Assert.IsNotNull(session.QueryRumor(1100));
            Assert.IsTrue(session.QueryRumorQuelled(1100));
            Assert.IsTrue(host.GlobalFlag(62) && host.GlobalFlag(63));
            Assert.AreEqual(fate + 1, session.QueryHeroFate()!.Value.Points);
            Assert.IsNull(session.QueryQuest(1013), "the botched mark was set and cleared again");
            Assert.AreEqual(SessionQuestState.Accepted, session.QueryGlobalQuest(1013));
            CollectionAssert.AreEqual(new[] { 52 }, session.QueryHeroBlessings(SessionBlessingKind.Blessing)!.Select(b => b.Number).ToArray());
            CollectionAssert.AreEqual(new[] { 53 }, session.QueryHeroBlessings(SessionBlessingKind.Curse)!.Select(b => b.Number).ToArray());
            // ARC-UI-3873: each add leaves one receipt for the message window.
            CollectionAssert.AreEqual(new SessionBlessingReceipt[] { new(SessionBlessingKind.Blessing, 52), new(SessionBlessingKind.Curse, 53) }, session.TakeBlessingReceipts().ToArray());
            Assert.IsTrue(host.GlobalFlag(64), "the blessing was held at once");
            Assert.IsFalse(host.GlobalFlag(65), "the curse number was 53, not 52");
            Assert.IsTrue(host.HasBlessing(host.Pc, 52, false) == true && host.HasBlessing(host.Pc, 52, true) == false);
        });
    }

    // Without the effect rule of a blessing number the host cannot add it: the effects are rejected and the session's blessing list stays as it is.
    [TestMethod]
    public void A_blessing_without_the_hosts_effect_rule_is_refused()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var gate = Gate(781);
            var host = Host(session, content, gate);
            var ran = host.Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, session.QueryHeroBlessings(SessionBlessingKind.Blessing)!.Count);
            Assert.IsTrue(host.GlobalFlag(66), "the flag the script set before the blessing applied at its line (ARC-SCRIPT-4370), the blessing itself is refused");
        });
    }

    // ARC-SCRIPT-020: a held item's use script runs on its origin map's inventory row; its outcome decides the use.
    [TestMethod]
    public void An_item_s_use_script_runs_with_the_pc_as_the_user_and_its_outcome_decides()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var items = new AreaInventoryMap(1, new([], [new SessionSeedItem(Entity(6), Facts(60), new CellCoord(16, 20)), new SessionSeedItem(Entity(7), Facts(61), new CellCoord(17, 20))]),
                new[] { Row(6, 13, 721, 60), Row(7, 13, 722, 61) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
            // Map 2 is shown: the item taken on map 1 runs on map 1's inventory row.
            var host = new AreaUseScriptHost(session, 2, [], [items], content);
            var go = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.RunDefault), (go.Outcome, go.Run!.Outcome), go.Detail);
            Assert.IsTrue(host.GlobalFlag(31));
            var stop = host.RunItemUse(1, Entity(7), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (stop.Outcome, stop.Run!.Outcome));
            Assert.IsTrue(host.GlobalFlag(32), "the effects apply either way, as the original's run does");
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunItemUse(2, Entity(6), session.Rules.Scripts).Outcome, "not a row of a loaded map");
        });
    }

    // ARC-SCRIPT-2789: an item's use script may loop over everyone in the vicinity (Joachim's note to Virgil, 1567). A run the host refuses is a refused run, which applied nothing: the reading goes on (ReadingGoesOn), as it does after run default, and stops only after skip default or rejected effects.
    [TestMethod]
    public void An_item_use_script_may_loop_over_the_vicinity_and_a_failed_line_leaves_the_scripts_own_return()
    {
        Assert.IsTrue(AreaUseScriptHost.Admission.FocusKinds.Contains(ScrFocusKind.EveryoneInVicinity));
        Assert.IsTrue(AreaUseScriptHost.Admission.FocusKinds.Contains(ScrFocusKind.AnyoneInVicinity));
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var items = new AreaInventoryMap(1, new([], [new SessionSeedItem(Entity(6), Facts(60), new CellCoord(16, 20)), new SessionSeedItem(Entity(7), Facts(61), new CellCoord(17, 20)), new SessionSeedItem(Entity(8), Facts(62), new CellCoord(18, 20))]),
                new[] { Row(6, 13, 772, 60), Row(7, 13, 753, 61), Row(8, 13, 721, 62) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
            var host = new AreaUseScriptHost(session, 1, [], [items], content);
            var loop = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (loop.Outcome, loop.Run!.Outcome), loop.Detail);
            Assert.IsTrue(host.GlobalFlag(45), "the loop ran to its end and the script went on");
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(loop), "skip default stops the reading, as in the original");

            var lacking = host.RunItemUse(1, Entity(7), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, 116), (lacking.Outcome, lacking.Run!.LineFailures.Single().Refusal.Type), lacking.Detail);
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(lacking), "ARC-SCRIPT-3527: the failed line goes on to the script's own skip default");
            Assert.IsTrue(AreaUseScriptHost.ReadingGoesOn(new(AreaScriptedUseOutcome.Refused, null, [], null, "x")), "a refused run is a gap of the model, not the original's stop");

            var go = host.RunItemUse(1, Entity(8), session.Rules.Scripts);
            Assert.IsTrue(AreaUseScriptHost.ReadingGoesOn(go), go.Detail);
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(new(AreaScriptedUseOutcome.EffectsRejected, null, [], null, "x")));
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(new(AreaScriptedUseOutcome.ContentUnavailable, null, [], null, "x")));
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(new(AreaScriptedUseOutcome.TeleportRefused, null, [], null, "x")));
        });
    }

    // ARC-SCRIPT-3914 (ledger TZ46, TZ47): the use host answers get skill with the hero's level (not modelled without a hero), and an item use whose script asks for a conversation applies nothing.
    [TestMethod]
    public void The_player_points_answer_get_skill_and_open_no_conversation_from_an_item_use()
    {
        WithContent(content =>
        {
            var items = new AreaInventoryMap(1, new([], [new SessionSeedItem(Entity(6), Facts(60), new CellCoord(16, 20)), new SessionSeedItem(Entity(7), Facts(61), new CellCoord(17, 20))]),
                new[] { Row(6, 13, 764, 60), Row(7, 13, 704, 61) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
            using var session = ConversationSessionFixture.CreateWithHero();
            var host = new AreaUseScriptHost(session, 1, [], [items], content);
            var skill = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, skill.Outcome, skill.Detail);
            Assert.IsTrue(host.GlobalFlag(76), "the hero's level was read and stored");
            var talk = host.RunItemUse(1, Entity(7), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, talk.Outcome, talk.Detail);
            StringAssert.Contains(talk.Detail, "is not opened at this point");
            Assert.IsNull(talk.Dialog);

            using var bare = ConversationSessionFixture.Create();
            var unanswered = new AreaUseScriptHost(bare, 1, [], [items], content).RunItemUse(1, Entity(6), bare.Rules.Scripts);
            Assert.IsTrue(unanswered.Run!.Unanswered(), unanswered.Detail);
        });
    }

    // ARC-SCRIPT-3914 (ledger TZ47): a use click hands the conversation of the NPC its script names to the caller; a bed's run that asks for one is refused at the dialog (the line before it applied at its line, ARC-SCRIPT-4370).
    [TestMethod]
    public void A_use_click_hands_over_a_conversation_and_a_beds_run_that_asks_for_one_is_refused()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(9, 16, 0, 9000);
            var gate = Gate(765);
            var used = new AreaUseScriptHost(session, 1, [gate, npc], [Inventory()], content).Run(gate, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, used.Outcome, used.Detail);
            Assert.AreEqual((new ScrObjectRef(1, Entity(9)), 766, 3), (used.Dialog!.Npc!, used.Dialog.Script, used.Dialog.Node));

            var bed = Gate(767);
            var host = new AreaUseScriptHost(session, 1, [bed], [Inventory()], content);
            var rest = host.RunBed(bed, session.Rules.Scripts);
            Assert.AreEqual((AreaBedAnswer.NotModelled, AreaScriptedUseOutcome.EffectsRejected), (rest.Answer, rest.Use.Outcome), rest.Use.Detail);
            Assert.IsTrue(host.GlobalFlag(77), "the line before the dialog applied at its line");
        });
    }

    // ARC-SCRIPT-2752 (SX3): the use item with skill of an item's use script starts the NPC user's goal 40 through the AI host; the hero as the user, another skill and a target that is no portal leave the run unapplied.
    [TestMethod]
    public void An_item_s_use_item_with_skill_starts_the_npc_users_goal_40_for_pick_locks_on_a_portal_only()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(8, 16, 0, 9000);
            var items = new AreaInventoryMap(1, new([], [new SessionSeedItem(Entity(6), Facts(60), new CellCoord(16, 20)), new SessionSeedItem(Entity(7), Facts(61), new CellCoord(17, 20))]),
                new[] { Row(6, 13, 723, 60), Row(7, 13, 724, 61) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
            var asked = new List<(string Npc, string? Item, string Target, int Skill, int Modifier)>();
            var portal = true;
            var openable = new AreaScriptOpenable(new SessionOpenable(new SessionMapId(1), "oid:door"), new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Portal, 0, 0, 0), new Arcanum.Simulation.Locks.PortalArt(true, 3, 7), 3);
            AreaUseScriptHost Open(bool ai) => new(session, 1, [npc], [items], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                Openable: _ => portal ? openable : null, ScriptUseItemWithSkill: ai ? (who, item, target, skill, modifier) => { asked.Add((who, item, target, skill, modifier)); return "started"; } : null));
            var user = new ScrObjectRef(1, AreaUseScriptHost.EntityId(npc));
            var host = Open(true);
            var ran = host.RunItemUse(1, Entity(6), session.Rules.Scripts, "oid:door", user);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.SkipDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(npc), (string?)Entity(6), "oid:door", 14, 5) }, asked, "the starter is asked with the user, the item, the target, the skill and the modifier");
            Assert.AreEqual("started", host.LastSkillUse);
            asked.Clear();
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunItemUse(1, Entity(7), session.Rules.Scripts, "oid:door", user).Outcome, "only pick locks takes the modifier");
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunItemUse(1, Entity(6), session.Rules.Scripts, "oid:door").Outcome, "the hero's goal 40 is the hero host's");
            portal = false;
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunItemUse(1, Entity(6), session.Rules.Scripts, "oid:crate", user).Outcome, "a target that is no portal");
            portal = true;
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Open(false).RunItemUse(1, Entity(6), session.Rules.Scripts, "oid:door", user).Outcome, "no AI host");
            Assert.AreEqual(0, asked.Count, "a refused run starts nothing");
        });
    }

    // ARC-DEV-316 (B32 tail): an item taken on another map runs its use script on the row of its home map, which the host reads through
    // OtherMapRow (the viewer wires the inventory host's resolver); without it the item is not a row of a loaded map.
    [TestMethod]
    public void An_item_taken_on_a_map_the_host_was_not_given_runs_its_use_script_through_the_other_map_row()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var home = new AreaInventoryMap(1, new([], [new SessionSeedItem(Entity(6), Facts(60), new CellCoord(16, 20))]),
                new[] { Row(6, 13, 721, 60) }.ToDictionary(row => Entity(row.Key.SourceIndex)));
            var asked = new List<ScrObjectRef>();
            var host = new AreaUseScriptHost(session, 2, [], [], content)
            {
                OtherMapRow = obj => { asked.Add(obj); return obj.Map == 1 && home.TryGetRow(obj.Code, out var row) ? row : null; },
            };
            var go = host.RunItemUse(1, Entity(6), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.RunDefault), (go.Outcome, go.Run!.Outcome), go.Detail);
            Assert.IsTrue(host.GlobalFlag(31), "the script's effects apply");
            Assert.IsTrue(asked.Count > 0 && asked.All(obj => obj == new ScrObjectRef(1, Entity(6))), "only the running item is asked, on its origin map");
            Assert.IsNull(host.IsDead(new ScrObjectRef(1, Entity(6))), "outside an item's use run an object of an unheld map has no row");
            Assert.IsTrue(asked.All(obj => obj == new ScrObjectRef(1, Entity(6))), "no row is asked outside the item's run");
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, host.RunItemUse(3, Entity(6), session.Rules.Scripts).Outcome, "a map the answer does not know");
            var without = new AreaUseScriptHost(session, 2, [], [], content);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, without.RunItemUse(1, Entity(6), session.Rules.Scripts).Outcome, "no answer: not a row of a loaded map");
        });
    }
}
