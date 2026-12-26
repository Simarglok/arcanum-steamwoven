using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-WORLD-114: an NPC's heartbeat script through the use-script host (<see cref="AreaUseScriptHost.RunHeartbeat"/>) over an
/// invented content stack and map (no original data): kill (58) goes to the world, toggle state (56) switches the NPC off as a map change
/// that the map's gone set reads, the heartbeat slot is written back, and what the viewer cannot apply leaves the run unapplied. The
/// opt-in check runs the installed Crash Site pre-made heroes' scripts.</summary>
[TestClass]
public sealed class AreaHeartbeatScriptTests
{
    private const byte Attachee = 1, Local = 2, Number = 3, GlobalFlag = 4, Everyone = 8, Looped = 10, Player = 21;
    private const int ChosenFlag = 2350;

    internal static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    internal static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    internal static ScrObjectRef Ref(int index) => new(1, Entity(index));

    // A row with a heartbeat slot (point 19), optionally a dialog slot (point 9), and its object flags.
    internal static AreaObjectRecord Row(int index, int type, int script, uint objectFlags = 0, int dialog = 0, int? faction = null, int point = ScrPoint.Heartbeat)
    {
        var slots = new List<AreaSparseElement> { new(point, [0, 0, script]) };
        if (dialog != 0) slots.Insert(0, new(ScrPoint.Dialog, [0, 0, dialog]));
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, slots, null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, objectFlags, [], null),
        };
        if (faction is { } f) fields.Add(new(81, AreaPresence.Value, AreaValueOrigin.Instance, f, [], null));
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], fields, true, true, true);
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

    internal static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-world-114-");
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
            // 781: the pre-made heroes' shape: chosen (flag 2350) switches itself off, removes the script and skips the default; else it
            // kills itself and runs the default.
            Write("scr/00781hero.scr", Program(
                If(new(ScrCatalogue.Condition.Equal, (GlobalFlag, ChosenFlag), N(1)), new(ScrCatalogue.Action.DoNothing), new(ScrCatalogue.Action.Goto, N(4))),
                Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.RemoveThisScript)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault)),
                Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 782: toggles its attachee and runs the default (twice switches it back on).
            Write("scr/00782toggle.scr", Program(Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4146: 880 destroys its attachee and runs the default.
            Write("scr/00880destroy.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 783: a dialog, outside the heartbeat set.
            Write("scr/00783talk.scr", Program(Do(new(ScrCatalogue.Action.Dialog, (Attachee, -1), N(1))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // ARC-SCRIPT-047: 784 is the opening talk's heartbeat (1100's shape): for everyone in the vicinity, a looped PC gets a call-ex of
            // the attachee's dialog point at line 1; then it removes itself and skips the default. 785 is the dialog script it calls: line 1
            // sets local flag 2 and asks for node 3.
            Write("scr/00784opening.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (Everyone, 0))),
                Do(new(ScrCatalogue.Action.GetObjectType, (Looped, 0), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(15)), new(ScrCatalogue.Action.DoNothing), new(ScrCatalogue.Action.Goto, N(6))),
                Do(new(ScrCatalogue.Action.CallScriptEx, (Attachee, -1), N(ScrPoint.Dialog), N(1), (Looped, 0))),
                Do(new(ScrCatalogue.Action.RemoveThisScript)),
                Do(new(ScrCatalogue.Action.ReturnSkipDefault)),
                Do(new(ScrCatalogue.Action.LoopEnd))));
            Write("scr/00785talk.scr", Program(
                Do(new(ScrCatalogue.Action.ReturnSkipDefault)),
                Do(new(ScrCatalogue.Action.SetLocalFlag, N(2))),
                Do(new(ScrCatalogue.Action.Dialog, N(3)))));
            // ARC-SCRIPT-049: 786 sets its attachee's faction to 11 (2756's shape) and runs the default. 787 skips the default when its
            // attachee is switched off or dead, or (2700's shape) when the player is within 5 tiles; 788 asks for 785 in 2 seconds (1914's).
            Write("scr/00786faction.scr", Program(Do(new(ScrCatalogue.Action.SetFaction, (Attachee, -1), N(11))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00787near.scr", Program(
                If(new(ScrCatalogue.Condition.IsSwitchedOff, (Attachee, -1)), new(ScrCatalogue.Action.ReturnSkipDefault), new(ScrCatalogue.Action.DoNothing)),
                If(new(ScrCatalogue.Condition.IsDead, (Attachee, -1)), new(ScrCatalogue.Action.ReturnSkipDefault), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.DistanceBetween, (Attachee, -1), (Player, 0), (Local, 0))),
                If(new(ScrCatalogue.Condition.LessOrEqual, (Local, 0), N(5)), new(ScrCatalogue.Action.ReturnSkipDefault), new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00788later.scr", Program(
                Do(new(ScrCatalogue.Action.CallScriptIn, N(785), N(0), (Attachee, -1), (Attachee, -1), N(2))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-DEV-231 (S14a, GT158–GT161): 789 walks its attachee to a tile and 790 runs it to a tile (script 1717's shape: a literal tile), then both run the default.
            Write("scr/00789walk.scr", Program(Do(new(ScrCatalogue.Action.WalkTo, (Attachee, -1), N(40), N(50))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00790run.scr", Program(Do(new(ScrCatalogue.Action.RunTo, (Attachee, -1), N(41), N(51))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00792heal.scr", Program(Do(new(ScrCatalogue.Action.HealFatigue, (Attachee, -1), N(8))), Do(new(ScrCatalogue.Action.HealFatigue, (Attachee, -1), N(-5))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00793animate.scr", Program(Do(new(ScrCatalogue.Action.PerformAnimation, (Attachee, -1), N(13))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00794steal.scr", Program(Do(new(ScrCatalogue.Action.StealCoins, (Attachee, -1), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00795prone.scr", Program(Do(new(ScrCatalogue.Action.BecomeProne, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-DEV-241: 796 has its attachee cast spell 7 free and unresistable at the player (122), 797 casts spell 8 at the player with no caster, unresistable (136).
            Write("scr/00796cast.scr", Program(Do(new(ScrCatalogue.Action.CastFreeUnresistableSpell, (Attachee, -1), N(7), (Player, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-DEV-243: 798 deals 9 fire damage (type 3, apply unresistable 138) to its attachee and then 4 normal damage (60) to the player, 799 heals the attachee 6 hit points (75).
            Write("scr/00798damage.scr", Program(Do(new(ScrCatalogue.Action.DamageUnresistable, (Attachee, -1), N(9), N(3))), Do(new(ScrCatalogue.Action.Damage, (Player, 0), N(4), N(0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-DEV-254 (GT198-GT203): taking-damage scripts (point 23): 801 skips the default (cancels), 802 runs it, 803 only falls off its end (the original skips the default there too).
            Write("scr/00801cancel.scr", Program(Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            Write("scr/00802allow.scr", Program(Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00803falloff.scr", Program(Do(new(ScrCatalogue.Action.SetLocalFlag, N(1)))));
            // ARC-DEV-3728: 817 draws from the generator into a local and skips the default.
            Write("scr/00817draw.scr", Program(Do(new(ScrCatalogue.Action.Random, N(1), N(1000), (Local, 0))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // ARC-DEV-3728: 818 prints a line and skips the default (script 3052's shape).
            Write("scr/00818prints.scr", Program(Do(new(ScrCatalogue.Action.PrintLine, N(1), N(6))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            // ARC-DEV-254: 804 deals 3 normal damage to its attachee from a taking-damage slot (a nested damage, GT200).
            Write("scr/00804nested.scr", Program(Do(new(ScrCatalogue.Action.Damage, (Attachee, -1), N(3), N(0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-AI-2821 (TQ14): 816 is a will-KOS script that vetoes the kill-on-sight (skips the default) only for a candidate that is the player (object type 15), and lets the evaluation go on for any other candidate.
            Write("scr/00816kosplayer.scr", Program(
                Do(new(ScrCatalogue.Action.GetObjectType, (0, -1), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(15)), new(ScrCatalogue.Action.ReturnSkipDefault), new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00799heal.scr", Program(Do(new(ScrCatalogue.Action.HealHitPoints, (Attachee, -1), N(6))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-DEV-244: 800 has the player cast spell 9 (48) at its attachee.
            Write("scr/00800pccast.scr", Program(Do(new(ScrCatalogue.Action.CastSpell, (Player, 0), N(9), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-WORLD-2038 (ledger TT20): 910 teleports its attachee to a literal tile of map 5000 (script 1385's shape), 911 the player, 912 the attachee and the player (one slot).
            Write("scr/00910tele.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00911telepc.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Player, 0), N(5000), N(31), N(41))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00912telemix.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.Teleport, (Player, 0), N(5000), N(31), N(41))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00797caston.scr", Program(Do(new(ScrCatalogue.Action.CastUnresistableSpellOn, N(8), (Player, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-1294 (RM6): 807 stops spell 11 on its attachee; 808 stops spell 12 on the player.
            Write("scr/00807stopspell.scr", Program(Do(new(ScrCatalogue.Action.StopSpellOnObject, N(11), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-1620 (TI6): 809 has its attachee attack the player (the victims first, the attacker second, as 36 reads them), 810 has the player attack its attachee (the shape of the dialog script 1000's lines), then both run the default.
            Write("scr/00809attacks.scr", Program(Do(new(ScrCatalogue.Action.Attack, (Player, 0), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00810attacked.scr", Program(Do(new(ScrCatalogue.Action.Attack, (Attachee, -1), (Player, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00811walkattack.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))), Do(new(ScrCatalogue.Action.Attack, (Player, 0), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-1842 (#1322, TI6): 812 is the shape of the installed NPC-leader scripts (2201 at the first heartbeat, 30117, 30119, 30124 and 30126 at the heartbeat): for everyone in the vicinity, the attachee is made to follow a looped NPC
            // (force 1; the installed ones pick it by name, here by type 16). The attachee itself is looped too, and the session refuses it as its own leader without stopping the run. 813 makes the attachee follow the player.
            Write("scr/00812npcleader.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (Everyone, 0))),
                Do(new(ScrCatalogue.Action.GetObjectType, (Looped, 0), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(16)), new(ScrCatalogue.Action.MakeFollow, (Attachee, -1), (Looped, 0)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 814 is the shape of the dying scripts 30118 and 30127: for everyone in the vicinity, the looped object casts spell 58 free (118) at the dying attachee; the installed ones pick the caster by name, here by the following condition (18):
            // the attachee follows the looped object.
            Write("scr/00814leadercast.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (Everyone, 0))),
                If(new(ScrCatalogue.Condition.FollowingPc, (Attachee, -1), (Looped, 0)), new(ScrCatalogue.Action.CastFreeSpell, (Looped, 0), N(58), (Attachee, -1)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 815 destroys its attachee (a dying script's destroy, 68).
            // ARC-SCRIPT-2773 (#1899): 940 sets the chosen flag when its attachee follows its triggerer (condition 18); 941 makes its attachee follow its triggerer (the installed pair: 14 make follows), then sets the flag when its attachee follows its triggerer.
            Write("scr/00940followstrig.scr", Program(
                If(new(ScrCatalogue.Condition.FollowingPc, (Attachee, -1), (0, -1)), new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00941followthentest.scr", Program(
                Do(new(ScrCatalogue.Action.MakeFollow, (Attachee, -1), (0, -1))),
                If(new(ScrCatalogue.Condition.FollowingPc, (Attachee, -1), (0, -1)), new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00815destroy.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00813followpc.scr", Program(Do(new(ScrCatalogue.Action.MakeFollow, (Attachee, -1), (Player, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00808stoppc.scr", Program(Do(new(ScrCatalogue.Action.StopSpellOnObject, N(12), (Player, 0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-1360: 806 has the shape of 2787, the heartbeat of the NPC in the first building: PC quest 1158 unknown: run the default; else switch the attachee on (toggle state) and remove the script.
            Write("scr/00806quest.scr", Program(
                If(new(ScrCatalogue.Condition.PcQuestState, (Player, 0), N(1158), N(0)), new(ScrCatalogue.Action.Goto, N(3)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                Do(new(ScrCatalogue.Action.RemoveThisScript)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-1359: 805 is script 1717's shape (the Crash Site's Molochean agent): with global flag 2323 set it sets its day and night standpoints to a literal tile, reads where it stands into two
            // variables (get location) and runs to the tile of those variables; without the flag it runs the default at once.
            Write("scr/00805agent.scr", Program(
                If(new(ScrCatalogue.Condition.GlobalFlag, N(2323)), new(ScrCatalogue.Action.DoNothing), new(ScrCatalogue.Action.ReturnRunDefault)),
                Do(new(ScrCatalogue.Action.SetDayStandpoint, (Attachee, -1), N(480), N(521))),
                Do(new(ScrCatalogue.Action.SetNightStandpoint, (Attachee, -1), N(480), N(521))),
                Do(new(ScrCatalogue.Action.GetLocation, (Attachee, -1), (Local, 0), (Local, 1))),
                Do(new(ScrCatalogue.Action.RunTo, (Attachee, -1), (Local, 0), (Local, 1))),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4093 (ledger IAT7): 920 is a fade then a call script in (785, 5 s); 921 the call then the fade; 922 is a make follow then a follower loop.
            Write("scr/00920fadecall.scr", Program(Do(new(ScrCatalogue.Action.Fade, N(2000), N(0), N(0), N(0))),
                Do(new(ScrCatalogue.Action.CallScriptIn, N(785), N(0), (Attachee, -1), (Attachee, -1), N(5))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00921callfade.scr", Program(Do(new(ScrCatalogue.Action.CallScriptIn, N(785), N(0), (Attachee, -1), (Attachee, -1), N(5))),
                Do(new(ScrCatalogue.Action.Fade, N(2000), N(0), N(0), N(0))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 922 (1116's shape): for everyone in the vicinity, an NPC is made to follow the attachee; then a loop over the attachee's followers sets the chosen flag.
            Write("scr/00922followthenloop.scr", Program(
                Do(new(ScrCatalogue.Action.LoopFor, (Everyone, 0))),
                Do(new(ScrCatalogue.Action.GetObjectType, (Looped, 0), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(16)), new(ScrCatalogue.Action.MakeFollow, (Looped, 0), (Attachee, -1)), new(ScrCatalogue.Action.DoNothing)),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.LoopFor, (2, -1))),
                Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))),
                Do(new(ScrCatalogue.Action.LoopEnd)),
                Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4357 (ledger IAT11): 923 kills its attachee, then sets the chosen flag; 924 sets the flag, then kills; 925 toggles its attachee and sets the flag when it reads it switched off;
            // 926 destroys its attachee, then sets the flag.
            Write("scr/00923killflag.scr", Program(Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00924flagkill.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00925togglethenread.scr", Program(Do(new(ScrCatalogue.Action.ToggleState, (Attachee, -1))),
                If(new(ScrCatalogue.Condition.IsSwitchedOff, (Attachee, -1)), new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag)), new(ScrCatalogue.Action.DoNothing)), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00926destroyflag.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (Attachee, -1))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // ARC-SCRIPT-4377: 927 sets the chosen flag (applied at its line) and its local flag 1, then calls an unreadable script (929); 928 raises a quest state the session refuses (the line fails at its line and the refusal keeps the reason).
            Write("scr/00927unreadablecall.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))), Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))),
                Do(new(ScrCatalogue.Action.CallScript, N(929), N(0), (Attachee, -1), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            // 928 sets a quest state outside 0..6 for the player, which the session refuses at its line, then sets the chosen flag.
            Write("scr/00928badflag.scr", Program(Do(new(ScrCatalogue.Action.SetPcQuestState, (Player, 0), N(1), N(9))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(ChosenFlag))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00929unreadable.scr", [1, 2, 3]);
            Write("scr/00791offmap.scr", Program(Do(new(ScrCatalogue.Action.WalkTo, (Attachee, -1), N(-3), N(5))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, List<ScrObjectRef>? kills, params AreaObjectRecord[] shown) =>
        HostAt(session, content, kills, null, shown);

    private static AreaUseScriptHost HostAt(GameSessionOwner session, ScriptContent content, List<ScrObjectRef>? kills, Arcanum.Simulation.Movement.CellCoord? pc,
        params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => pc, _ => false, _ => null, () => null,
            kills is null ? null : obj => { kills.Add(obj); return true; }));

    private static void SetFlag(GameSessionOwner session, int flag)
    {
        var flags = session.Flags;
        Assert.AreEqual(GlobalFlagWriteDisposition.Applied,
            flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(flag), true)).Disposition);
    }

    // ARC-SCRIPT-4146: the installed 2749's and 1338's shape: the heartbeat destroys its NPC and runs the default.
    [TestMethod]
    public void A_heartbeat_that_destroys_its_npc_ends_its_tick_chain_also_after_a_load()
    {
        WithContent(content =>
        {
            using var f = AreaAiHostRebindTests.Open();
            var row = f.RowA with
            {
                EffectiveFields = [.. f.RowA.EffectiveFields.Select(x => x.Slot == 31
                    ? new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(ScrPoint.Heartbeat, [0, 0, 880])], null) : x)],
            };
            var runs = 0;
            AreaAiScene Scene(AreaAiHostRebindTests.Fixture g) => g.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(g, row)]) with
            {
                Shared = AreaAiEmptyScene.Shared with
                {
                    Heartbeat = (point, _) =>
                    {
                        if (point != Arcanum.Simulation.Ai.AiScriptPoint.Heartbeat) return true;
                        runs++;
                        var ran = new AreaUseScriptHost(g.Session, 1, [row], [], content,
                            new AreaScriptWorld(() => null, _ => false, _ => null, () => null, _ => false, _ => false)).RunHeartbeat(row, ScrPoint.Heartbeat, g.Session.Rules.Scripts);
                        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
                        return ran.Run!.Outcome == ScrOutcome.RunDefault;
                    },
                },
            };
            void Pump(AreaAiHostRebindTests.Fixture g)
            {
                for (var frame = 0; frame < 20; frame++)
                {
                    Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, g.Session.JumpClocks(g.Session.QueryClockSnapshot().Token, 6000).Disposition);
                    Assert.AreEqual(GameSessionFailure.None, g.Session.ProcessEvents(g.Events!).Failure);
                }
            }

            Assert.AreEqual(0, f.Build(Scene(f)).ScheduleTicks());
            Assert.IsNotNull(f.Session.QueryAiTick(f.A));
            Pump(f);
            Assert.AreEqual(1, runs, "the destroyed NPC's heartbeat fired once");
            Assert.IsTrue(AreaUseScriptHost.Destroyed(f.Session, 1, f.A));
            Assert.IsNull(f.Session.QueryAiTick(f.A), "no next tick");

            // A load: the host starts chains again; a destroyed NPC's due tick (also the one an older save holds) is dropped without running.
            using var loaded = f.Reload();
            var host = loaded.Build(Scene(loaded));
            Assert.IsNull(loaded.Session.QueryAiTick(f.A), "the save holds no tick of it");
            host.ScheduleTicks();
            Assert.AreEqual(GameSessionDisposition.Changed, loaded.Session.ScheduleAiTick(loaded.Session.Version, new() { Entity = f.A, Start = SessionAiTickStart.Immediate }).Disposition);
            Pump(loaded);
            Assert.AreEqual(1, runs, "no heartbeat of it after the load");
            Assert.IsNull(loaded.Session.QueryAiTick(f.A));
        });
    }

    // ARC-WORLD-2038 (ledger TT20): a heartbeat's teleport of its attachee (script 1385's shape) is a request the script records after the run applied; the hero's is not modelled (no heartbeat script asks for it), nor is one that moves the hero and the NPC together.
    [TestMethod]
    public void A_heartbeat_teleport_of_its_attachee_is_a_request_recorded_after_the_run_applied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 910);
            var log = new List<string>();
            string? refusal = null;
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                NpcTeleportRefusal: t => { log.Add($"check {t.Object.Code}"); return refusal; },
                RequestNpcTeleport: t => log.Add($"request {t.Object.Code} {t.X},{t.Y}"));
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, world);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(Ref(1), ran.NpcTeleports.Single().Object);
            CollectionAssert.AreEqual(new[] { $"check {Entity(1)}", $"request {Entity(1)} 30,40" }, log, "asked first, recorded after the run applied");

            // The host's refusal (a follower, a cell it does not hold) leaves the run unapplied, nothing recorded.
            log.Clear(); refusal = "target not held";
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { $"check {Entity(1)}" }, log);

            // The hero's teleport, and one that moves both, are not applied.
            var hero = Row(2, 16, 911); var both = Row(3, 16, 912);
            var more = new AreaUseScriptHost(session, 1, [hero, both], [], content, world);
            log.Clear(); refusal = null;
            Assert.AreEqual(AreaScriptedUseOutcome.TeleportRefused, more.RunHeartbeat(hero, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, more.RunHeartbeat(both, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, log.Count, "nothing recorded for either");
        });
    }

    [TestMethod]
    public void The_heartbeat_and_talk_sets_admit_teleport_and_fade_and_teleport()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission, AreaScriptHost.Admission, AreaScriptHost.TalkAdmission, AreaScriptHost.SkillAdmission })
        {
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.Teleport), set.Id);
            Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.FadeAndTeleport), set.Id);
        }
    }

    [TestMethod]
    public void An_unchosen_hero_is_killed_through_the_world_and_keeps_its_script()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 781);
            var kills = new List<ScrObjectRef>();
            var ran = Host(session, content, kills, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(ScrOutcome.RunDefault, ran.Run!.Outcome);
            CollectionAssert.AreEqual(new[] { Ref(1) }, kills);
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, Entity(1)));
            Assert.IsNull(session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(1), AreaUseScriptHost.SlotProperty(ScrPoint.Heartbeat, "script"))));
        });
    }

    [TestMethod]
    public void The_chosen_hero_is_switched_off_its_script_removed_and_the_map_no_longer_has_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            SetFlag(session, ChosenFlag);
            var npc = Row(1, 16, 781);
            var kills = new List<ScrObjectRef>();
            var host = Host(session, content, kills, npc);
            var targets = new AreaObjectTargets(1, [npc], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            Assert.AreEqual(0, targets.Gone(session).Count);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(ScrOutcome.SkipDefault, ran.Run!.Outcome);
            Assert.AreEqual(0, kills.Count);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, Entity(1)));
            CollectionAssert.AreEqual(new[] { npc.Key }, targets.Gone(session).ToArray());
            // The heartbeat slot holds no script now: the next tick runs nothing.
            Assert.AreEqual(new ScrSlot(0, 0, 0), host.Slot(Ref(1), ScrPoint.Heartbeat));
            var again = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.IsNull(again.Run?.Script, again.Detail);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, Entity(1)), "still off");
        });
    }

    [TestMethod]
    public void A_second_toggle_switches_the_npc_back_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 782);
            var host = Host(session, content, null, npc);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, Entity(1)));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, Entity(1)));
            Assert.IsNull(session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(1), AreaUseScriptHost.OffProperty)), "back to its map data");
        });
    }

    [TestMethod]
    public void What_the_viewer_cannot_apply_leaves_the_run_unapplied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // A kill without the world's kill.
            var npc = Row(1, 16, 781);
            var noKill = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, noKill.Outcome, noKill.Detail);
            // A kill the world says it cannot apply (no combat values) is refused before anything applies.
            var kills = new List<ScrObjectRef>();
            var cannot = new AreaUseScriptHost(session, 1, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                obj => { kills.Add(obj); return true; }, _ => false)).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, cannot.Outcome, cannot.Detail);
            Assert.AreEqual(0, kills.Count);
            // ARC-SCRIPT-1360: switching on an NPC its map data has off is applied (the flag flips over the data's, the toggle key is not used).
            var off = Row(2, 16, 782, objectFlags: 0x2);
            var on = Host(session, content, null, off).RunHeartbeat(off, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, on.Outcome, on.Detail);
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, Entity(2)));
            Assert.IsFalse(AreaUseScriptHost.NpcOff(session, 1, Entity(2), 0x2));
            // A line outside the heartbeat set fails alone (ARC-SCRIPT-3527); a row that is no NPC is refused.
            var talker = Row(3, 16, 783);
            var talked = Host(session, content, null, talker).RunHeartbeat(talker, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrCatalogue.Action.Dialog), (talked.Outcome, talked.Run!.LineFailures.Single().Refusal.Type), talked.Detail);
            var scenery = Row(4, 3, 782);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, Host(session, content, null, scenery).RunHeartbeat(scenery, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.Throws<ArgumentOutOfRangeException>(() => Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Use, session.Rules.Scripts));
            Assert.AreEqual(0, new AreaObjectTargets(1, [npc, off, talker], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null).Gone(session).Count,
                "nothing is off now: the NPC stored off was switched on");
        });
    }

    [TestMethod]
    public void An_opening_heartbeat_asks_for_the_npc_s_talk_once_the_pc_is_near_and_keeps_the_dialog_slot()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // The NPC stands at (11, 20); the vicinity reaches 10 tiles on both axes (PG13).
            var npc = Row(1, 16, 784, dialog: 785);
            var far = HostAt(session, content, null, new(22, 20), npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, far.Outcome, far.Detail);
            Assert.IsNull(far.Dialog, "the PC is 11 tiles away");
            Assert.AreEqual((ScrOutcome.SkipDefault, 784), (far.Run!.Outcome, Host(session, content, null, npc).Slot(Ref(1), ScrPoint.Heartbeat)!.Value.Script));

            var host = HostAt(session, content, null, new(21, 30), npc);
            var near = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, near.Outcome, near.Detail);
            Assert.AreEqual(new ScrDialogStart(host.Pc, Ref(1), 785, 2, 3), near.Dialog, "at the dialog point");
            // The heartbeat removed itself; the dialog slot keeps the flag its run set, under the keys the dialog host reads.
            Assert.AreEqual(new ScrSlot(0, 0, 0), host.Slot(Ref(1), ScrPoint.Heartbeat));
            Assert.AreEqual(new ScrSlot(785, 1u << 2, 0), host.Slot(Ref(1), ScrPoint.Dialog));
            Assert.AreEqual(1L << 2, session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(1), AreaConversationState.LocalFlagsProperty)));
        });
    }

    [TestMethod]
    public void Set_faction_keeps_the_npc_s_new_faction_which_its_readers_take()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 786, faction: 4);
            var ran = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(11L, session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(1), AreaUseScriptHost.FactionProperty)));
            Assert.AreEqual(11, AreaUseScriptHost.Faction(session, npc, 4));
            Assert.AreEqual((0, 11), AreaConversationHost.Scope(npc, session));
            Assert.AreEqual((0, 4), AreaConversationHost.Scope(npc), "the map data's");
            // A faction equal to the map data's clears the key.
            var member = Row(2, 16, 786, faction: 11);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, member).RunHeartbeat(member, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.IsNull(session.QueryMapChange(new SessionMapId(1), MapChangeKey.ForEntity(Entity(2), AreaUseScriptHost.FactionProperty)));
        });
    }

    [TestMethod]
    public void Switched_off_dead_and_the_distance_to_the_player_steer_the_heartbeat()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // The NPC stands at (11, 20).
            var npc = Row(1, 16, 787);
            var near = HostAt(session, content, null, new(14, 22), npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual((ScrOutcome.SkipDefault, 3), (near.Run!.Outcome, near.Run.StopLine), "3 tiles away");
            var far = HostAt(session, content, null, new(17, 20), npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(ScrOutcome.RunDefault, far.Run!.Outcome, "6 tiles away");
            // Off in its map data, or switched off by a script.
            var off = Row(2, 16, 787, objectFlags: 0x2);
            Assert.AreEqual(0, HostAt(session, content, null, new(30, 20), off).RunHeartbeat(off, ScrPoint.Heartbeat, session.Rules.Scripts).Run!.StopLine);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
                [new(new SessionMapId(1), MapChangeKey.ForEntity(Entity(1), AreaUseScriptHost.OffProperty), 1)]).Disposition);
            Assert.AreEqual(0, HostAt(session, content, null, new(30, 20), npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Run!.StopLine);
            var host = HostAt(session, content, null, new(30, 20), npc);
            Assert.AreEqual((false, false), (host.IsSwitchedOff(host.Pc), host.IsDead(host.Pc)), "the PC is neither");
            Assert.IsNull(host.IsDead(new ScrObjectRef(1, "oid:unknown")), "no loaded row");
            // Dead as the session holds it (a kill).
            var dead = Row(3, 16, 787);
            Assert.AreEqual(GameSessionDisposition.Changed,
                session.Kill(session.Version, SessionLifeTarget.Critter(Entity(3), new Arcanum.Simulation.Combat.LifeFacts(), default)).Disposition);
            var killed = HostAt(session, content, null, new(30, 20), dead);
            Assert.IsTrue(killed.IsDead(Ref(3)));
            Assert.AreEqual(1, killed.RunHeartbeat(dead, ScrPoint.Heartbeat, session.Rules.Scripts).Run!.StopLine);
        });
    }

    [TestMethod]
    public void Call_script_in_from_a_heartbeat_goes_to_the_session_queue()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 788);
            var ran = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var call = session.QueryScriptCalls().Single();
            Assert.AreEqual((785, 0, 16000L), (call.Call.Script, call.Call.Line, call.DeadlineMs - session.QueryClockSnapshot().GameTimestampMs));
        });
    }

    [TestMethod]
    public void A_heartbeat_that_reads_its_own_location_sets_its_standpoints_and_runs_whole_only_with_its_story_flag()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var walkers = new List<(string Npc, Arcanum.Simulation.Movement.CellCoord Cell, bool Run)>();
            var agent = Row(1, 16, 805); // stands at (11, 20)
            var host = new AreaUseScriptHost(session, 1, [agent], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptWalk: (npc, cell, running) => { walkers.Add((npc, cell, running)); return "started"; }));
            var entity = AreaUseScriptHost.EntityId(agent);

            var before = host.RunHeartbeat(agent, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(ScrOutcome.RunDefault, before.Run!.Outcome, "no story flag: the script ends at line 0 without a refusal");
            Assert.AreEqual(0, walkers.Count);
            Assert.IsNull(AreaUseScriptHost.Standpoint(session, 1, entity, day: true));

            SetFlag(session, 2323);
            var after = host.RunHeartbeat(agent, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreNotEqual(AreaScriptedUseOutcome.Refused, after.Outcome, after.Detail);
            Assert.AreEqual(ScrOutcome.RunDefault, after.Run!.Outcome);
            Assert.AreEqual(new AreaRouteLocation(480, 521), AreaUseScriptHost.Standpoint(session, 1, entity, day: true));
            Assert.AreEqual(new AreaRouteLocation(480, 521), AreaUseScriptHost.Standpoint(session, 1, entity, day: false));
            CollectionAssert.AreEqual(new[] { (entity, new Arcanum.Simulation.Movement.CellCoord(11, 20), true) }, walkers, "get location gave the tile it stands on, run to started the goal 74 run");
        });
    }

    [TestMethod]
    public void A_heartbeat_s_walk_to_and_run_to_start_the_goal_in_the_ai_host_and_the_script_goes_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var walkers = new List<(string Npc, Arcanum.Simulation.Movement.CellCoord Cell, bool Run)>();
            var walk = Row(1, 16, 789);
            var run = Row(2, 16, 790);
            var host = new AreaUseScriptHost(session, 1, [walk, run], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptWalk: (npc, cell, running) => { walkers.Add((npc, cell, running)); return "started"; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(walk, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(run, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(walk), new Arcanum.Simulation.Movement.CellCoord(40, 50), false),
                (AreaUseScriptHost.EntityId(run), new Arcanum.Simulation.Movement.CellCoord(41, 51), true) }, walkers);
            Assert.AreEqual("started", host.LastWalk);
        });
    }

    [TestMethod]
    public void A_heartbeat_s_heal_fatigue_goes_to_the_life_step_with_a_positive_amount_only()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var healed = new List<(string Npc, int Amount)>();
            var npc = Row(1, 16, 792);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                HealFatigue: (obj, amount) => { healed.Add((obj.Code, amount)); return true; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(npc), 8) }, healed, "GT162: a negative amount (it raises the damage in the original) is not modelled");
            var without = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, without.Outcome, "no life step: the run is left unapplied");
        });
    }

    [TestMethod]
    public void A_heartbeat_s_perform_animation_goes_to_the_ai_host()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string Npc, int Animation)>();
            var npc = Row(1, 16, 793);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptAnimate: (who, animation) => { asked.Add((who, animation)); return "started"; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(npc), 13) }, asked);
            Assert.AreEqual("started", host.LastAnimation);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no AI host: left unapplied");
        });
    }

    [TestMethod]
    public void A_heartbeat_s_steal_goes_to_the_ai_host_for_an_npc_pair_only()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string Thief, string Victim)>();
            var npc = Row(1, 16, 794);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptSteal: (thief, victim) => { asked.Add((thief, victim)); return "started"; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(npc), AreaUseScriptHost.EntityId(npc)) }, asked);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no AI host: left unapplied");
        });
    }

    [TestMethod]
    public void A_heartbeat_s_casts_go_to_the_ai_host_with_the_caster_the_target_the_spell_and_the_flags()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string? Caster, string Target, int Spell, bool Free, bool Unresistable)>();
            var by = Row(1, 16, 796);
            var none = Row(2, 16, 797);
            var host = new AreaUseScriptHost(session, 1, [by, none], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptCast: (caster, target, spell, free, unresistable) => { asked.Add((caster, target, spell, free, unresistable)); return "cast"; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(by, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(none, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[]
            {
                ((string?)AreaUseScriptHost.EntityId(by), Arcanum.Simulation.Ai.AiSchedulerRules.Pc, 7, true, true),
                ((string?)null, Arcanum.Simulation.Ai.AiSchedulerRules.Pc, 8, false, true),
            }, asked);
            Assert.AreEqual("cast", host.LastCast);
            // ARC-DEV-244: the PC as caster goes to the viewer with the scheduler id of the PC.
            var byPc = Row(3, 16, 800);
            var pcHost = new AreaUseScriptHost(session, 1, [byPc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptCast: (caster, target, spell, free, unresistable) => { asked.Add((caster, target, spell, free, unresistable)); return "cast"; }));
            asked.Clear();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, pcHost.RunHeartbeat(byPc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { ((string?)Arcanum.Simulation.Ai.AiSchedulerRules.Pc, AreaUseScriptHost.EntityId(byPc), 9, false, false) }, asked);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, by).RunHeartbeat(by, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no AI host: left unapplied");
        });
    }

    [TestMethod]
    public void A_script_attack_raises_the_attack_event_in_the_ai_host_for_a_critter_attacker_in_the_heartbeat_placed_and_dying_sets()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string Attacker, string Victim)>();
            AreaScriptWorld World() => new(() => null, _ => false, _ => null, () => null, ScriptAttack: (attacker, victim) => { asked.Add((attacker, victim)); return "None"; });
            foreach (var set in new[] { AreaUseScriptHost.Admission })
                Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.Attack), set.Id);
            // The NPC attacks the PC (the PC is a victim by its scheduler id), and the PC attacks the NPC.
            var attacker = Row(1, 16, 809);
            var host = new AreaUseScriptHost(session, 1, [attacker], [], content, World());
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(attacker, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(attacker), Arcanum.Simulation.Ai.AiSchedulerRules.Pc) }, asked);
            Assert.AreEqual("None", host.LastAttack);
            asked.Clear();
            var victim = Row(2, 16, 810);
            var pcHost = new AreaUseScriptHost(session, 1, [victim], [], content, World());
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, pcHost.RunHeartbeat(victim, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (Arcanum.Simulation.Ai.AiSchedulerRules.Pc, AreaUseScriptHost.EntityId(victim)) }, asked);
            // No AI host: the run is left unapplied.
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, attacker).RunHeartbeat(attacker, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
        });
    }

    [TestMethod]
    public void A_script_attack_by_a_non_critter_object_of_the_shown_map_goes_to_the_ai_host_and_an_item_attacker_is_refused_at_its_line_with_a_named_reason()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string Attacker, string Victim)>();
            AreaScriptWorld World() => new(() => null, _ => false, _ => null, () => null, ScriptAttack: (attacker, victim) => { asked.Add((attacker, victim)); return "ObjectAttacker"; });
            // ARC-SCRIPT-1679: the scenery's script (type 3, 811) sets a global flag and then has the attachee attack the player (a taking-damage run, which any object type has): 0x447D2F gives the event no type test of the attacker,
            // so the object goes to the AI host (its object facts, #1619) and the run is applied whole, the flag included.
            var scenery = Row(1, 3, 811, point: ScrPoint.TakingDamage);
            var host = new AreaUseScriptHost(session, 1, [scenery], [], content, World());
            var run = host.RunTakingDamage(AreaUseScriptHost.EntityId(scenery), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(scenery), Arcanum.Simulation.Ai.AiSchedulerRules.Pc) }, asked);
            Assert.AreEqual("ObjectAttacker", host.LastAttack);
            Assert.IsTrue(host.GlobalFlag(ChosenFlag), "the flag before the attack applied with it");
            // An item as the attacker (type 6, the AI host describes no item) refuses the run whole, nothing applied before it.
            asked.Clear();
            using var itemSession = ConversationSessionFixture.Create();
            var item = Row(2, 6, 811, point: ScrPoint.TakingDamage);
            var itemHost = new AreaUseScriptHost(itemSession, 1, [item], [], content, World());
            var refused = itemHost.RunTakingDamage(AreaUseScriptHost.EntityId(item), null, itemSession.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, refused.Outcome);
            Assert.AreEqual(0, asked.Count);
            Assert.IsTrue(itemHost.GlobalFlag(ChosenFlag), "the flag line before the refused attack applied at its line (IAD4)");
            StringAssert.Contains(refused.Detail, "an item");
            var request = new ScrObjectStateRequest(ScrObjectStateChange.Attack, Ref(2), Other: Ref(1));
            StringAssert.Contains(itemHost.AttackRefusal(request with { Other = Ref(2) })!, "an item");
            Assert.IsNull(host.AttackRefusal(request), "the scenery");
            Assert.IsNull(host.AttackRefusal(request with { Other = new ScrObjectRef(1, AreaScriptHost.PcCode) }));
            StringAssert.Contains(host.AttackRefusal(request with { Other = new ScrObjectRef(2, "oid:other") })!, "another map");
            StringAssert.Contains(host.AttackRefusal(request with { Other = Ref(9) })!, "no loaded row");
            StringAssert.Contains(host.AttackRefusal(request with { Other = null })!, "no attacker");
        });
    }

    [TestMethod]
    public void A_carried_follower_named_by_its_home_map_attacks_and_is_attacked_by_identity_not_by_map()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string Attacker, string Victim)>();
            // The follower's record is a row of its home map (2); the viewer says it stands on the shown map (1) by giving its live cell.
            var follower = Row(3, 16, 809);
            var standing = new HashSet<string>();
            var maps = new[] { new AreaInventoryMap(2, new([new(AreaUseScriptHost.EntityId(follower), SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [AreaUseScriptHost.EntityId(follower)] = follower }) };
            var host = new AreaUseScriptHost(session, 1, [Row(1, 16, 810)], maps, content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                CritterCell: obj => standing.Contains(obj.Code) ? new CellCoord(10, 10) : null, ScriptAttack: (attacker, victim) => { asked.Add((attacker, victim)); return "None"; }));
            var home = new ScrObjectRef(2, AreaUseScriptHost.EntityId(follower));
            var request = new ScrObjectStateRequest(ScrObjectStateChange.Attack, Ref(1), Other: home);
            // Away (another map's critter that stands nowhere here): refused as before, and skipped as a victim.
            StringAssert.Contains(host.AttackRefusal(request)!, "another map");
            host.ApplyScriptAttack(new(ScrObjectStateChange.Attack, home, Other: Ref(1)));
            Assert.AreEqual(0, asked.Count, "a victim that stands elsewhere is left as it is");
            // Standing here: by identity it is an attacker and a victim.
            standing.Add(home.Code);
            Assert.IsNull(host.AttackRefusal(request));
            host.ApplyScriptAttack(request);
            host.ApplyScriptAttack(new(ScrObjectStateChange.Attack, home, Other: Ref(1)));
            CollectionAssert.AreEqual(new[] { (home.Code, Entity(1)), (Entity(1), home.Code) }, asked);
        });
    }

    [TestMethod]
    public void A_heartbeat_make_follow_joins_the_attachee_under_a_looped_npc_and_the_script_leader_query_names_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // ARC-SCRIPT-1842 (#1322): the attachee (1) and two NPCs near it (2, 3); the PC stands near too but is no NPC. The loop joins the attachee under 2, then under 3 (leaving 2): one leader at a time.
            var follower = Row(1, 16, 812);
            var first = Row(2, 16, 0);
            var second = Row(3, 16, 0);
            var host = HostAt(session, content, null, new CellCoord(12, 20), follower, second, first);
            // ARC-SCRIPT-2975 (ledger VL3): the vicinity lists the newest row first, so rows 3, 2 in the snapshot make the loop visit 2, then 3.
            var run = host.RunHeartbeat(follower, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail + ": the self-join refusal does not stop the applied run");
            Assert.AreEqual(ScrOutcome.RunDefault, run.Run!.Outcome);
            Assert.AreEqual(Entity(3), session.QueryLeader(Entity(1)));
            CollectionAssert.AreEqual(new[] { Entity(1) }, session.QueryFollowers(Entity(3)).ToArray());
            Assert.AreEqual(0, session.QueryFollowers(Entity(2)).Count, "left with the second join");
            Assert.IsNull(session.QueryPcLeader(Entity(1)), "no PC at the top of the chain");
            Assert.AreEqual(0, session.QueryParty().Followers.Count, "the hero's party is untouched");
            // 0x45DE00 through the script host: the NPC leader on the critter's map; the leader itself has none, nor has the PC.
            Assert.AreEqual(Ref(3), host.Leader(Ref(1)));
            Assert.IsNull(host.Leader(Ref(3)));
            Assert.IsNull(host.Leader(new ScrObjectRef(1, AreaScriptHost.PcCode)));
            // The same join again changes nothing.
            var version = session.Version;
            Assert.IsTrue(host.ApplyMakeFollow(new(ScrObjectStateChange.MakeFollow, Ref(1), Other: Ref(3))));
            Assert.AreEqual(version, session.Version);
            // 813: the attachee is made to follow the PC; it leaves the NPC leader's array and the leader query answers the PC.
            var toPc = Row(1, 16, 813);
            var pcHost = HostAt(session, content, null, new CellCoord(12, 20), toPc, first, second);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, pcHost.RunHeartbeat(toPc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, session.QueryFollowers(Entity(3)).Count);
            Assert.AreEqual(AreaScriptHost.PcCode, session.QueryLeader(Entity(1)));
            Assert.AreEqual(new ScrObjectRef(1, AreaScriptHost.PcCode), pcHost.Leader(Ref(1)));
        });
    }

    [TestMethod]
    public void The_group_focus_kinds_list_the_followers_the_session_holds_of_the_triggerer()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // ARC-SCRIPT-2319 (GF2, GF5): the follower array of an NPC leader, of the PC, and nothing for a follower, a free NPC or a non-NPC row.
            var follower = Row(1, 16, 812);
            var host = HostAt(session, content, null, new CellCoord(12, 20), follower, Row(3, 16, 0), Row(2, 16, 0));
            host.RunHeartbeat(follower, ScrPoint.Heartbeat, session.Rules.Scripts);
            CollectionAssert.AreEqual(new[] { Ref(1) }, host.FollowersOf(Ref(3)).ToArray(), "the NPC leader's array");
            Assert.AreEqual(0, host.FollowersOf(Ref(1)).Count, "a follower that leads no one");
            Assert.AreEqual(0, host.FollowersOf(Ref(2)).Count, "left with the second join");
            Assert.AreEqual(0, host.FollowersOf(new ScrObjectRef(1, "ffffffff")).Count, "an object the host holds no row of");
            Assert.AreEqual(0, host.FollowersOf(new ScrObjectRef(1, AreaScriptHost.PcCode)).Count, "the hero has no party follower yet");
            // 813: the attachee follows the PC: the party array holds it, the NPC leader's no longer.
            var toPc = Row(1, 16, 813);
            var pcHost = HostAt(session, content, null, new CellCoord(12, 20), toPc, Row(3, 16, 0), Row(2, 16, 0));
            pcHost.RunHeartbeat(toPc, ScrPoint.Heartbeat, session.Rules.Scripts);
            CollectionAssert.AreEqual(new[] { Ref(1) }, pcHost.FollowersOf(new ScrObjectRef(1, AreaScriptHost.PcCode)).ToArray());
            Assert.AreEqual(0, pcHost.FollowersOf(Ref(3)).Count);
        });
    }

    [TestMethod]
    public void A_dying_script_s_following_condition_finds_the_npc_leader_and_its_free_cast_goes_to_the_ai_host_with_that_caster()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // ARC-SCRIPT-1842 (#1322): the dying follower (1) of the NPC leader (2) beside another NPC (3): only the leader casts, at the attachee (30118's and 30127's Create Undead by their leader).
            var dying = Row(1, 16, 814, point: ScrPoint.Dying);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, Entity(1), Entity(2)).Disposition);
            var asked = new List<(string? Caster, string Target, int Spell, bool Free, bool Unresistable)>();
            var host = new AreaUseScriptHost(session, 1, [dying, Row(2, 16, 0), Row(3, 16, 0)], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptCast: (caster, target, spell, free, unresistable) => { asked.Add((caster, target, spell, free, unresistable)); return "cast"; }));
            var run = host.RunDying(Entity(1), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            CollectionAssert.AreEqual(new[] { ((string?)Entity(2), Entity(1), 58, true, false) }, asked);
        });
    }

    // ARC-SCRIPT-2773 (tail of #1899): the use host of the shown map (1) runs a dying script whose triggerer is named by another map (7): a leader and a follower are one object by their id, not by their map. The installed
    // scripts reach the pairs (the census in ScrLeaderQueryCensusRealDataTests). The use host joins at the make follow's line, so the session already answers a later following test; the run's own list of joins (InlineLeaders)
    // is not told apart from it here, and the leader comparison is what these runs pin.
    private static bool DyingRun(int script, bool led, ScrObjectRef killer, out string detail, bool carried = false)
    {
        var flag = false; var text = "";
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            if (led) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, Entity(1), Entity(2)).Disposition);
            // A carried follower: its record is a row of its home map (7) too, and the viewer says it stands on the shown map (1) by giving its live cell.
            var homeRows = new[] { Row(1, 16, 0), Row(2, 16, 0), Row(3, 16, 0) }.ToDictionary(AreaUseScriptHost.EntityId);
            var maps = carried ? [new AreaInventoryMap(7, new([.. homeRows.Keys.Select(id => new SessionSeedHolder(id, SessionHolderKind.Npc, false, false, [], []))], []), homeRows)] : Array.Empty<AreaInventoryMap>();
            var host = new AreaUseScriptHost(session, 1, [Row(1, 16, script, point: ScrPoint.Dying), Row(2, 16, 0), Row(3, 16, 0)], maps, content,
                new AreaScriptWorld(() => null, _ => false, _ => null, () => null, CritterCell: carried ? _ => new CellCoord(5, 5) : null));
            var run = host.RunDying(Entity(1), killer, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Outcome + ": " + run.Detail);
            flag = host.GlobalFlag(ChosenFlag); text = run.Detail ?? "";
        });
        detail = text;
        return flag;
    }

    [TestMethod]
    public void A_following_test_finds_the_leader_named_by_another_map_as_the_same_object()
    {
        Assert.IsTrue(DyingRun(940, true, new(7, Entity(2)), out _), "the leader named by the other map");
        Assert.IsTrue(DyingRun(940, true, new(1, Entity(2)), out _), "the leader named by the shown map");
        Assert.IsFalse(DyingRun(940, true, new(7, Entity(3)), out _), "another critter of the other map");
        Assert.IsFalse(DyingRun(940, false, new(7, Entity(2)), out _), "no leader at all");
    }

    [TestMethod]
    public void A_make_follow_under_a_carried_leader_named_by_another_map_is_read_by_the_later_following_test()
    {
        // The installed pair: the attachee made to follow the triggerer, then tested against it. The leader is a carried NPC named by its home map (7) and standing on the shown map (1): the join is by id, and the later test finds it.
        Assert.IsTrue(DyingRun(941, false, new(7, Entity(2)), out var detail, carried: true), "the leader named by the other map: " + detail);
        // Not covered: a make follow whose follower is a carried critter named by another map (the census names the follower as the attachee or the looped object; whether a loop over a carried leader's followers reaches it was not traced).
    }

    [TestMethod]
    public void A_script_destroy_of_an_npc_that_leads_or_follows_an_npc_is_refused_whole()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            // ARC-SCRIPT-1842: the destroy writes a map change only and never reaches the session's unlink (0x45E180), so a linked NPC is left as it is.
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, Entity(2), Entity(1)).Disposition);
            var host = new AreaUseScriptHost(session, 1, [Row(1, 16, 815, point: ScrPoint.Dying), Row(2, 16, 815, point: ScrPoint.Dying), Row(3, 16, 815, point: ScrPoint.Dying)], [], content,
                new AreaScriptWorld(() => null, _ => false, _ => null, () => null));
            foreach (var linked in new[] { 1, 2 })
            {
                var run = host.RunDying(Entity(linked), null, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, run.Outcome, linked.ToString());
                StringAssert.Contains(run.Detail, "leads or follows an NPC");
            }
            var free = host.RunDying(Entity(3), null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, free.Outcome, free.Detail);
        });
    }

    [TestMethod]
    public void A_make_follow_of_or_under_an_npc_that_stands_elsewhere_is_refused_whole_and_the_pc_as_the_follower_does_nothing()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var host = Host(session, content, null, Row(1, 16, 0), Row(2, 16, 0));
            var request = new ScrObjectStateRequest(ScrObjectStateChange.MakeFollow, Ref(2), Other: Ref(1));
            Assert.IsNull(host.MakeFollowRefusal(request));
            Assert.IsNull(host.MakeFollowRefusal(request with { Other = new ScrObjectRef(1, AreaScriptHost.PcCode) }));
            Assert.IsNull(host.MakeFollowRefusal(request with { Object = new ScrObjectRef(1, AreaScriptHost.PcCode) }), "the PC as the follower: the join does nothing");
            StringAssert.Contains(host.MakeFollowRefusal(request with { Object = new ScrObjectRef(2, "oid:away") })!, "only an NPC standing on the shown map follows");
            StringAssert.Contains(host.MakeFollowRefusal(request with { Other = new ScrObjectRef(2, "oid:away") })!, "only the PC or an NPC standing on the shown map leads");
            StringAssert.Contains(host.MakeFollowRefusal(request with { Other = null })!, "no leader");
            var version = session.Version;
            Assert.IsTrue(host.ApplyMakeFollow(request with { Object = new ScrObjectRef(1, AreaScriptHost.PcCode) }));
            Assert.AreEqual(version, session.Version, "nothing for the PC");
            // A cycle is refused by the session and the run goes on.
            Assert.IsTrue(host.ApplyMakeFollow(request));
            Assert.IsTrue(host.ApplyMakeFollow(request with { Object = Ref(1), Other = Ref(2) }));
            Assert.AreEqual(Entity(1), session.QueryLeader(Entity(2)));
            Assert.IsNull(session.QueryLeader(Entity(1)), "the cycle was not written");
        });
    }

    [TestMethod]
    public void A_heartbeat_s_stop_spell_goes_to_the_viewer_with_the_object_and_the_spell_and_the_run_goes_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<(string Object, int Spell)>();
            var npc = Row(1, 16, 807);
            var byPc = Row(2, 16, 808);
            AreaScriptWorld World() => new(() => null, _ => false, _ => null, () => null, ScriptStopSpell: (obj, spell) => { asked.Add((obj, spell)); return "stopped"; });
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.StopSpellOnObject));
            Assert.IsTrue(AreaUseScriptHost.Admission.Actions.Contains(ScrCatalogue.Action.StopSpellOnObject));
            var host = new AreaUseScriptHost(session, 1, [npc, byPc], [], content, World());
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(npc), 11) }, asked);
            Assert.AreEqual("stopped", host.LastStopSpell);
            // The PC goes by the scheduler id of the PC.
            asked.Clear();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(byPc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (Arcanum.Simulation.Ai.AiSchedulerRules.Pc, 12) }, asked);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no viewer answer: left unapplied");
        });
    }

    [TestMethod]
    public void A_heartbeat_s_damage_and_heal_go_to_the_viewer_with_the_victim_the_amount_the_type_and_the_flag()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var damaged = new List<(string Victim, int Amount, int Type, bool Unresistable)>();
            var healed = new List<(string Victim, int Amount)>();
            var hurt = Row(1, 16, 798);
            var heals = Row(2, 16, 799);
            var host = new AreaUseScriptHost(session, 1, [hurt, heals], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptDamage: (victim, amount, type, unresistable) => { damaged.Add((victim, amount, type, unresistable)); return "damaged"; },
                ScriptHeal: (victim, amount) => { healed.Add((victim, amount)); return "healed"; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(hurt, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(heals, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(hurt), 9, 3, true), (Arcanum.Simulation.Ai.AiSchedulerRules.Pc, 4, 0, false) }, damaged);
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(heals), 6) }, healed);
            Assert.AreEqual("healed", host.LastHeal);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, hurt).RunHeartbeat(hurt, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no viewer delegate: left unapplied");
        });
    }

    [TestMethod]
    public void A_script_damage_to_a_destroyed_object_still_asks_its_taking_damage_script_but_deals_nothing()
    {
        // ARC-DEV-261 (GT198): the point-0x17 script comes before the destroyed gate, so a destroyed NPC is asked all the same (flag 0x1, GT195); its damage is not applied.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var damaged = new List<string>();
            var asked = new List<string>();
            var gone = Row(1, 16, 798, objectFlags: 0x1);
            var live = Row(2, 16, 798);
            var host = new AreaUseScriptHost(session, 1, [gone, live], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptDamage: (victim, amount, type, unresistable) => { damaged.Add(victim); return "damaged"; }, ScriptDamageAsk: code => { asked.Add(code); return true; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(gone, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(gone) }, asked, "the destroyed NPC's script is asked");
            CollectionAssert.AreEqual(new[] { Arcanum.Simulation.Ai.AiSchedulerRules.Pc }, damaged, "only the PC's damage of the script is applied");
            asked.Clear(); damaged.Clear();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(live, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, asked.Count, "a live NPC goes to the damage delegate, which asks the script itself");
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(live), Arcanum.Simulation.Ai.AiSchedulerRules.Pc }, damaged);
        });
    }

    [TestMethod]
    public void A_taking_damage_script_cancels_the_damage_only_when_it_skips_the_default()
    {
        // ARC-DEV-254: point 23 runs for any object type (an NPC 16 and a door 3 here), with the damager as the triggerer; skip default (and a script that runs off its end) cancels, run default and no script do not.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var cancels = Row(1, 16, 801, point: ScrPoint.TakingDamage);
            var allows = Row(2, 16, 802, point: ScrPoint.TakingDamage);
            var door = Row(3, 3, 801, point: ScrPoint.TakingDamage);
            var falls = Row(4, 16, 803, point: ScrPoint.TakingDamage);
            var none = Row(5, 16, 0, point: ScrPoint.TakingDamage);
            var other = Row(6, 16, 801); // a script at the heartbeat point only
            var host = Host(session, content, null, cancels, allows, door, falls, none, other);
            var rules = session.Rules.Scripts;
            bool Vetoed(AreaObjectRecord row, ScrObjectRef? by = null) => AreaUseScriptHost.TakingDamageVetoes(host.RunTakingDamage(AreaUseScriptHost.EntityId(row), by, rules));
            Assert.IsTrue(Vetoed(cancels));
            Assert.IsTrue(Vetoed(cancels, new ScrObjectRef(1, AreaUseScriptHost.EntityId(allows))), "with an attacker as the triggerer");
            Assert.IsFalse(Vetoed(allows));
            Assert.IsTrue(Vetoed(door), "a door's script runs too");
            Assert.IsTrue(Vetoed(falls), "a script that ends without a return skips the default");
            Assert.IsFalse(Vetoed(none), "script 0");
            Assert.IsFalse(Vetoed(other), "no slot at the point");
            Assert.IsFalse(AreaUseScriptHost.TakingDamageVetoes(host.RunTakingDamage("oid:nobody", null, rules)), "not a row of the shown map");
        });
    }

    [TestMethod]
    public void A_will_kos_script_vetoes_the_kill_on_sight_only_when_it_skips_the_default_for_that_candidate()
    {
        // ARC-AI-2821 (TQ14, 0x4AE120): point 22 of the deciding NPC runs with the candidate as the triggerer; skip default vetoes, run default, no script, another point and an NPC of no map do not.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var vetoes = Row(1, 16, 801, point: ScrPoint.WillKos);
            var allows = Row(2, 16, 802, point: ScrPoint.WillKos);
            var byCandidate = Row(3, 16, 816, point: ScrPoint.WillKos);
            var none = Row(4, 16, 0, point: ScrPoint.WillKos);
            var other = Row(5, 16, 801); // a script at the heartbeat point only
            var door = Row(6, 3, 801, point: ScrPoint.WillKos); // not an NPC: the deciding NPC is one
            var absent = Row(7, 16, 999, point: ScrPoint.WillKos); // a script number with no file: the interpreter answers "run default"
            var host = Host(session, content, null, vetoes, allows, byCandidate, none, other, door, absent);
            var rules = session.Rules.Scripts;
            var hero = host.Pc;
            var npcCandidate = new ScrObjectRef(1, AreaUseScriptHost.EntityId(allows));
            bool Vetoed(AreaObjectRecord row, ScrObjectRef candidate) => AreaUseScriptHost.WillKosVetoes(host.RunWillKos(row, candidate, rules));
            Assert.IsTrue(Vetoed(vetoes, hero));
            Assert.IsTrue(Vetoed(vetoes, npcCandidate), "the candidate may be an NPC");
            Assert.IsFalse(Vetoed(allows, hero));
            Assert.IsTrue(Vetoed(byCandidate, hero), "the script reads the candidate as its triggerer (the player)");
            Assert.IsFalse(Vetoed(byCandidate, npcCandidate), "an NPC candidate is let through");
            Assert.IsFalse(Vetoed(none, hero), "script 0");
            Assert.IsFalse(Vetoed(absent, hero), "a script file that is missing vetoes nothing");
            Assert.IsFalse(Vetoed(other, hero), "no slot at the point");
            Assert.AreEqual(ScrStop.InvalidEvent, host.RunWillKos(vetoes, default, rules).Run!.Stop, "an empty candidate is refused by the dispatcher");
            var refused = host.RunWillKos(door, hero, rules);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, refused.Outcome);
            Assert.IsFalse(AreaUseScriptHost.WillKosVetoes(refused), "a run that was not applied vetoes nothing");
        });
    }

    [TestMethod]
    public void A_use_script_runs_for_any_object_with_any_triggerer_and_only_with_a_script_at_the_use_point()
    {
        // ARC-MAGIC-048 (E4-c, CN6, CN7): the Use component's call runs the point-1 script of an object of the shown map (an NPC 16, a door 3 and scenery 2 here) with the object itself as the triggerer, or with none, or with another
        // object; an object with no script at the use point (script 0, a heartbeat slot only) or not a row of the shown map has none and no run. The answer is the run's own: skip default, run default, off the end.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var skips = Row(1, 16, 801, point: ScrPoint.Use);
            var allows = Row(2, 16, 802, point: ScrPoint.Use);
            var door = Row(3, 3, 801, point: ScrPoint.Use);
            var scenery = Row(4, 2, 802, point: ScrPoint.Use);
            var falls = Row(5, 16, 803, point: ScrPoint.Use);
            var none = Row(6, 16, 0, point: ScrPoint.Use);
            var other = Row(7, 16, 801); // a script at the heartbeat point only
            var host = Host(session, content, null, skips, allows, door, scenery, falls, none, other);
            var rules = session.Rules.Scripts;
            AreaScriptedUse Use(AreaObjectRecord row, ScrObjectRef? by) => host.RunUseScript(AreaUseScriptHost.EntityId(row), by, by, rules);
            Assert.AreEqual(ScrOutcome.SkipDefault, Use(skips, Ref(1)).Run!.Outcome, "the object as its own triggerer");
            Assert.AreEqual(ScrOutcome.SkipDefault, Use(skips, null).Run!.Outcome, "no triggerer");
            Assert.AreEqual(ScrOutcome.SkipDefault, Use(skips, Ref(2)).Run!.Outcome, "another object as the triggerer");
            Assert.AreEqual(ScrOutcome.RunDefault, Use(allows, Ref(2)).Run!.Outcome);
            Assert.AreEqual(ScrOutcome.SkipDefault, Use(door, Ref(3)).Run!.Outcome, "a door's script runs too");
            Assert.AreEqual(ScrOutcome.RunDefault, Use(scenery, Ref(4)).Run!.Outcome, "scenery's script runs too");
            Assert.AreEqual(ScrOutcome.SkipDefault, Use(falls, Ref(5)).Run!.Outcome, "a script that ends without a return skips the default");
            Assert.IsNull(Use(none, Ref(6)).Run, "script 0");
            Assert.IsNull(Use(other, Ref(7)).Run, "no slot at the use point");
            Assert.IsNull(host.RunUseScript("oid:nobody", null, null, rules).Run, "not a row of the shown map");
        });
    }

    [TestMethod]
    public void An_examine_probe_answers_as_the_run_would_and_applies_nothing()
    {
        // ARC-DEV-3728: the hover-window check asks what a hover's examine run would answer without applying it to the session.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var skips = Row(1, 16, 801, point: ScrPoint.Examine);
            var allows = Row(2, 16, 802, point: ScrPoint.Examine);
            var writes = Row(3, 16, 803, point: ScrPoint.Examine); // sets a local flag: the slot would be written back
            var draws = Row(4, 16, 817, point: ScrPoint.Examine);
            var none = Row(5, 16, 0, point: ScrPoint.Examine);
            var prints = Row(6, 16, 818, point: ScrPoint.Examine);
            var host = Host(session, content, null, skips, allows, writes, draws, none, prints);
            var rules = session.Rules.Scripts;
            var before = session.Version;

            Assert.AreEqual(new AreaExamineProbe(801, true, true, false), host.ProbeExamine(skips, rules));
            Assert.AreEqual(new AreaExamineProbe(802, false, true, false), host.ProbeExamine(allows, rules));
            Assert.AreEqual(new AreaExamineProbe(803, true, false, false), host.ProbeExamine(writes, rules));
            Assert.AreEqual(new AreaExamineProbe(817, true, false, true), host.ProbeExamine(draws, rules));
            Assert.AreEqual(new AreaExamineProbe(818, true, true, false), host.ProbeExamine(prints, rules), "a printed line changes nothing in the game");
            Assert.IsNull(host.ProbeExamine(none, rules), "script 0");
            Assert.AreEqual(before, session.Version, "a probe changes nothing, a write or a draw included");

            // ARC-DEV-3782: only a body that skips by a script already run counts as skipping; one whose real answer is not known is passed over.
            AreaExamineChoice Choice(AreaObjectRecord row, bool scriptRun) => host.ProbeExamine(row, rules)!.Choose(scriptRun);
            foreach (var scriptRun in new[] { false, true })
            {
                Assert.AreEqual(AreaExamineChoice.Hover, Choice(allows, scriptRun));
                Assert.AreEqual(AreaExamineChoice.PassedOver, Choice(writes, scriptRun));
                Assert.AreEqual(AreaExamineChoice.PassedOver, Choice(draws, scriptRun));
                Assert.AreEqual(AreaExamineChoice.PassedOver, new AreaExamineProbe(817, false, false, true).Choose(scriptRun), "a draw may turn an answer that does not skip");
            }
            Assert.AreEqual(AreaExamineChoice.Hover, Choice(prints, false));
            Assert.AreEqual(AreaExamineChoice.Skipping, Choice(prints, true));

            Assert.IsTrue(AreaUseScriptHost.ExamineSkips(host.RunExamine(skips, rules)));
            Assert.IsTrue(AreaUseScriptHost.ExamineSkips(host.RunExamine(prints, rules)));
            Assert.AreEqual(before, session.Version, "the run of a script the probe says changes nothing leaves the session as it was");
            // A draw leaves the version alone, so the generator is compared with a session nobody probed.
            using var untouched = ConversationSessionFixture.Create();
            int Next(GameSessionOwner owner) => owner.Roll("test.probe", 1, 1_000_000).Roll!.Value;
            Assert.AreEqual(Next(untouched), Next(session), "the probes drew nothing");
            Assert.IsTrue(AreaUseScriptHost.ExamineSkips(host.RunExamine(draws, rules)));
            Assert.AreNotEqual(Next(untouched), Next(session), "outside a probe the draw is made");
        });
    }

    [TestMethod]
    public void An_examine_script_leaves_an_object_without_a_description_only_when_it_skips_the_default()
    {
        // ARC-DEV-326 (B18, HK22): the examine point 0 runs for any object type (an NPC 16, a door 3 and scenery 2 here) with the hero as the triggerer; skip default
        // (and a script that runs off its end) leaves no description, run default, no script and a point of another script do not.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var skips = Row(1, 16, 801, point: ScrPoint.Examine);
            var allows = Row(2, 16, 802, point: ScrPoint.Examine);
            var door = Row(3, 3, 801, point: ScrPoint.Examine);
            var scenery = Row(4, 2, 801, point: ScrPoint.Examine);
            var falls = Row(5, 16, 803, point: ScrPoint.Examine);
            var none = Row(6, 16, 0, point: ScrPoint.Examine);
            var other = Row(7, 16, 801); // a script at the heartbeat point only
            var host = Host(session, content, null, skips, allows, door, scenery, falls, none, other);
            var rules = session.Rules.Scripts;
            bool Skips(AreaObjectRecord row) => AreaUseScriptHost.ExamineSkips(host.RunExamine(row, rules));
            Assert.IsTrue(Skips(skips));
            Assert.IsFalse(Skips(allows));
            Assert.IsTrue(Skips(door), "a door's script runs too");
            Assert.IsTrue(Skips(scenery), "scenery's script runs too");
            Assert.IsTrue(Skips(falls), "a script that ends without a return skips the default");
            Assert.IsFalse(Skips(none), "script 0");
            Assert.IsFalse(Skips(other), "no slot at the point");
            var noScript = host.RunExamine(other, rules);
            Assert.IsNull(noScript.Run, "an object with no script at the point is not run (0x441980 finds no attachment)");
        });
    }

    [TestMethod]
    public void A_damage_dealt_by_a_taking_damage_script_skips_the_script_and_the_guard_clears_after_the_run()
    {
        // ARC-DEV-254 (GT200): the guard brackets the script call; a damage its actions deal meets no script (here: the damage goes through the world's delegate, which asks the host again).
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var row = Row(1, 16, 804, point: ScrPoint.TakingDamage);
            var asked = new List<(string Victim, int Amount)>();
            var nested = new List<string>();
            AreaUseScriptHost? host = null;
            host = new AreaUseScriptHost(session, 1, [row], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptDamage: (victim, amount, type, unresistable) =>
                {
                    asked.Add((victim, amount));
                    nested.Add(host!.RunTakingDamage(victim, null, session.Rules.Scripts).Detail);
                    return "damaged";
                }));
            var rules = session.Rules.Scripts;
            var ran = host.RunTakingDamage(AreaUseScriptHost.EntityId(row), null, rules);
            Assert.IsFalse(AreaUseScriptHost.TakingDamageVetoes(ran), "run default");
            CollectionAssert.AreEqual(new[] { (AreaUseScriptHost.EntityId(row), 3) }, asked);
            Assert.AreEqual(1, nested.Count);
            StringAssert.StartsWith(nested[0], "nested", "the nested damage found the guard set");
            // The guard is clear again: the script runs a second time (and deals its damage again).
            host.RunTakingDamage(AreaUseScriptHost.EntityId(row), null, rules);
            Assert.AreEqual(2, asked.Count);
        });
    }

    [TestMethod]
    public void A_heartbeat_s_become_prone_goes_to_the_ai_host()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var asked = new List<string>();
            var npc = Row(1, 16, 795);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptProne: who => { asked.Add(who); return "lying"; }));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { AreaUseScriptHost.EntityId(npc) }, asked);
            Assert.AreEqual("lying", host.LastProne);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no AI host: left unapplied");
        });
    }

    [TestMethod]
    public void A_walk_to_a_negative_tile_starts_nothing_and_a_host_without_the_ai_leaves_the_run_unapplied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var walkers = new List<string>();
            var offMap = Row(1, 16, 791);
            var host = new AreaUseScriptHost(session, 1, [offMap], [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
                ScriptWalk: (npc, _, _) => { walkers.Add(npc); return "started"; }));
            // GT158: a negative X is an off-map tile in the original (its Y reads -1); the project starts no walk to it.
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(offMap, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, walkers.Count);
            var plain = Row(1, 16, 789);
            var without = Host(session, content, null, plain).RunHeartbeat(plain, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, without.Outcome, "no AI host: the walk is not modelled and the run is left unapplied");
        });
    }

    // ---- ARC-SCRIPT-1360: an NPC the map data stores off, switched on by its heartbeat ----

    private const uint StoredOff = 0x4032, StoredOn = 0x4030;

    [TestMethod]
    public void A_quest_npc_the_data_stores_off_stays_off_until_its_quest_starts_then_its_heartbeat_switches_it_on()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 806, StoredOff);
            var host = Host(session, content, null, npc);
            var targets = new AreaObjectTargets(1, [npc], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, Entity(1), StoredOff));
            CollectionAssert.AreEqual(new[] { npc.Key }, targets.Gone(session).ToArray(), "an NPC stored off is gone from the scene");
            Assert.AreEqual(true, host.IsSwitchedOff(Ref(1)));

            // Quest 1158 unknown: the heartbeat answers "run the default" and changes nothing.
            var idle = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, idle.Outcome, idle.Detail);
            Assert.AreEqual(ScrOutcome.RunDefault, idle.Run!.Outcome);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, Entity(1), StoredOff));
            Assert.AreEqual(806, host.Slot(Ref(1), ScrPoint.Heartbeat)!.Value.Script);

            // Quest 1158 accepted: the heartbeat flips the flag, removes itself and the NPC is on the scene.
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetQuestState(session.Version, 1158, SessionQuestState.Accepted).Disposition);
            var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(ScrOutcome.RunDefault, ran.Run!.Outcome);
            Assert.IsFalse(AreaUseScriptHost.NpcOff(session, 1, Entity(1), StoredOff));
            Assert.AreEqual(0, targets.Gone(session).Count);
            Assert.AreEqual(false, host.IsSwitchedOff(Ref(1)));
            Assert.AreEqual(0, session.QueryObjectFlags(Entity(1)).Object((int)StoredOff) & 0x2, "the session holds the cleared bit over the data's");
            Assert.AreEqual(0, host.Slot(Ref(1), ScrPoint.Heartbeat)!.Value.Script, "the heartbeat removed itself");
            Assert.IsNull(host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Run?.Script, "once only");
            Assert.IsFalse(AreaUseScriptHost.NpcOff(session, 1, Entity(1), StoredOff), "still on");
        });
    }

    // ARC-WORLD-1436: the live overlay holds the data cell of an NPC the heartbeat switched on (the T0 evidence lists no blocker for a data-off record), so a combat step onto it is refused.
    [TestMethod]
    public void A_switched_on_npc_holds_its_data_cell_in_the_step_overlay_until_the_ai_walks_it_off()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(1, 16, 806, StoredOff);
            var stayingOff = Row(2, 16, 806, StoredOff);
            var onFromData = Row(3, 16, 0, StoredOn);
            var host = Host(session, content, null, npc, stayingOff, onFromData);
            var targets = new AreaObjectTargets(1, [npc, stayingOff, onFromData], new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
            Assert.AreEqual(0, targets.SwitchedOn(session).Count, "stored off and still off: not a blocker, and one stored on is the T0 evidence's own");
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetQuestState(session.Version, 1158, SessionQuestState.Accepted).Disposition);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            var held = targets.SwitchedOn(session);
            Assert.AreEqual((npc.Key, Entity(1), new Arcanum.Simulation.Movement.CellCoord(11, 20)), (held[0].Key, held[0].Entity, held[0].World));
            Assert.AreEqual(1, held.Count);
            Assert.AreSame(held, targets.SwitchedOn(session), "the same list while the session does not change");
            // The overlay holds the cell: a step onto it is a live actor's block, the same overlay is returned when it already holds it.
            var overlay = AreaOccupancy.None.WithHeld([new Arcanum.Simulation.Movement.CellCoord(11, 20)]);
            Assert.IsTrue(overlay.Occupied.Contains(new(11, 20)));
            Assert.AreSame(overlay, overlay.WithHeld([new Arcanum.Simulation.Movement.CellCoord(11, 20)]));
            // Switched off again by a toggle: it holds no cell.
            Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, Entity(1), SessionObjectFlagField.Object, 0x2, true, dataHas: false).Disposition);
            Assert.AreEqual(0, targets.SwitchedOn(session).Count, "switched off again: nothing to hold");
        });
    }

    [TestMethod]
    public void A_toggle_state_flips_the_data_off_bit_each_time_and_leaves_an_npc_stored_on_to_the_toggle_key()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var off = Row(1, 16, 782, StoredOff);
            var on = Row(2, 16, 782, StoredOn);
            var host = Host(session, content, null, off, on);
            host.RunHeartbeat(off, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.IsFalse(AreaUseScriptHost.NpcOff(session, 1, Entity(1), StoredOff), "switched on");
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, 1, Entity(1)), "the toggle key is not used for an NPC stored off");
            host.RunHeartbeat(off, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, Entity(1), StoredOff), "switched off again");
            Assert.AreEqual(0, session.QueryAllObjectFlags().Count, "the change over the data's is dropped when the data's value is back");
            host.RunHeartbeat(on, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.IsTrue(AreaUseScriptHost.NpcOff(session, 1, Entity(2), StoredOn));
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, 1, Entity(2)), "an NPC stored on keeps the toggle key");
            host.RunHeartbeat(on, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.IsFalse(AreaUseScriptHost.NpcOff(session, 1, Entity(2), StoredOn));
        });
    }

    // ---- opt-in: the installed Crash Site ----

    [TestMethod, TestCategory("RealData")]
    public void The_installed_crash_site_kills_the_eleven_unchosen_heroes_and_switches_the_chosen_one_off()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in heartbeat check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "Arcanum1-024-fixed"]), default);
        var rows = result.Area!.Snapshot.Objects;
        // The twelve NPCs whose heartbeat (point 19) is 1781 + i, the pre-made hero i's script (character-creation-evidence.md).
        var heroes = rows.Where(r => r.Type == 16 && AreaUseScriptHost.LoadedSlot(r, ScrPoint.Heartbeat) is { Script: >= 1781 and <= 1792 })
            .GroupBy(r => AreaUseScriptHost.EntityId(r)).Select(g => g.First()).OrderBy(r => AreaUseScriptHost.LoadedSlot(r, ScrPoint.Heartbeat)!.Value.Script).ToArray();
        Assert.AreEqual(12, heroes.Length);
        using var session = ConversationSessionFixture.Create(result.Area.Snapshot.RuntimeMap);
        // Solomon Doone (index 5, flag 2355) chosen, as in the owner's report.
        SetFlag(session, 2355);
        var kills = new List<ScrObjectRef>();
        var host = new AreaUseScriptHost(session, result.Area.Snapshot.RuntimeMap, rows, [], content,
            new AreaScriptWorld(() => null, _ => false, _ => null, () => null, obj => { kills.Add(obj); return true; }));
        foreach (var hero in heroes)
        {
            var ran = host.RunHeartbeat(hero, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        }
        var solomon = AreaUseScriptHost.EntityId(heroes[5]);
        CollectionAssert.AreEquivalent(heroes.Where((_, i) => i != 5).Select(h => AreaUseScriptHost.EntityId(h)).ToArray(), kills.Select(k => k.Code).ToArray());
        Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, result.Area.Snapshot.RuntimeMap, solomon));
        Assert.AreEqual(1, heroes.Count(h => AreaUseScriptHost.SwitchedOff(session, result.Area.Snapshot.RuntimeMap, AreaUseScriptHost.EntityId(h))));
    }

    // ARC-SCRIPT-047: Virgil's heartbeat 1100 at the Crash Site opens his talk with the PC as soon as the PC is within the vicinity (10
    // tiles on both axes): a call-ex of his dialog point 1324 at line 4, whose dialog action asks for node 1; the heartbeat then removes itself.
    [TestMethod, TestCategory("RealData")]
    public void Virgil_s_heartbeat_at_the_crash_site_opens_his_talk_once_the_pc_is_near()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in heartbeat check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "Arcanum1-024-fixed"]), default);
        var snapshot = result.Area!.Snapshot;
        var virgil = snapshot.Objects.Single(r => r.Type == 16 && AreaUseScriptHost.LoadedSlot(r, ScrPoint.Dialog) is { Script: 1324 });
        Assert.AreEqual(1100, AreaUseScriptHost.LoadedSlot(virgil, ScrPoint.Heartbeat)!.Value.Script);
        var at = new Arcanum.Simulation.Movement.CellCoord(checked((int)virgil.WorldX!.Value), checked((int)virgil.WorldY!.Value));
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        AreaUseScriptHost HostWithPc(Arcanum.Simulation.Movement.CellCoord pc) => new(session, snapshot.RuntimeMap, snapshot.Objects, [], content,
            new AreaScriptWorld(() => pc, _ => false, _ => null, () => null));
        var entity = new ScrObjectRef(snapshot.RuntimeMap, AreaUseScriptHost.EntityId(virgil));

        var far = HostWithPc(new(at.X + 11, at.Y)).RunHeartbeat(virgil, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, far.Outcome, far.Detail);
        Assert.IsNull(far.Dialog, "11 tiles away");

        var host = HostWithPc(new(at.X + 3, at.Y - 2));
        var near = host.RunHeartbeat(virgil, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, near.Outcome, near.Detail);
        Assert.AreEqual(new ScrDialogStart(host.Pc, entity, 1324, 4, 1), near.Dialog);
        Assert.AreEqual(ScrOutcome.SkipDefault, near.Run!.Outcome);
        Assert.AreEqual(0, host.Slot(entity, ScrPoint.Heartbeat)!.Value.Script, "the heartbeat removed itself");
        Assert.AreEqual(1324, host.Slot(entity, ScrPoint.Dialog)!.Value.Script);
        Assert.AreEqual(AreaConversationStartStatus.Started, AreaScriptHost.LoadDialog(content, 1324, 1, session.Rules.Data).Status);
        Assert.IsNull(host.RunHeartbeat(virgil, ScrPoint.Heartbeat, session.Rules.Scripts).Dialog, "once only");
    }
    // ARC-SCRIPT-1360: the NPC of the first building (prototype 17156, dialog 2786, dying 2788, heartbeat 2787) stands in its map data switched off, with his body resolved, and
    // the heartbeat switches him on once the PC's quest 1158 has started (the owner's report of 2026-11-12: the quest is accepted, the house is empty).
    [TestMethod, TestCategory("RealData")]
    public void The_installed_first_buildings_npc_is_stored_off_and_its_heartbeat_switches_him_on_when_quest_1158_starts()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in heartbeat check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(5, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "Arcanum1-024-fixed", "--area-map-sector", "1451,1302"]), default);
        var area = result.Area!;
        var snapshot = area.Snapshot;
        var npc = snapshot.Objects.Single(r => r.Type == 16 && r.PrototypeNumber == 17156);
        Assert.AreEqual((92894L, 83341L), (npc.WorldX, npc.WorldY));
        Assert.AreEqual(2787, AreaUseScriptHost.LoadedSlot(npc, ScrPoint.Heartbeat)!.Value.Script);
        var flags = (uint)npc.EffectiveFields.Single(f => f.Slot == 18).Number!.Value;
        Assert.AreEqual(0x2u, flags & 0x103u, "stored off, drawn once on");
        Assert.AreEqual(Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, npc.Disposition);
        Assert.IsTrue(snapshot.Visuals.Any(v => v.Key.Object == npc.Key), "its body is resolved");
        Assert.IsTrue(area.Plan.Commands.Any(c => c.Identity == npc.Key), "the scene plan holds its body");

        // The heartbeat is admitted whole by the heartbeat set.
        var program = content.Script(2787).Program!;
        Assert.IsTrue(ScrAdmission.Admit(program, AreaUseScriptHost.Admission).IsAdmitted, "2787 is admitted: " + ScrAdmission.Admit(program, AreaUseScriptHost.Admission).Refusal);

        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));
        var targets = new AreaObjectTargets(snapshot.RuntimeMap, snapshot.Objects, new Dictionary<AreaObjectKey, (string, SessionOpenableBaseline)>(), null);
        var entity = AreaUseScriptHost.EntityId(npc);
        Assert.IsTrue(targets.Gone(session).Contains(npc.Key), "hidden while the quest is unknown");
        var idle = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, idle.Outcome, idle.Detail);
        Assert.IsTrue(targets.Gone(session).Contains(npc.Key), "the heartbeat of an unknown quest changes nothing");

        Assert.AreEqual(GameSessionDisposition.Changed, session.SetQuestState(session.Version, 1158, SessionQuestState.Accepted).Disposition);
        var ran = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsFalse(targets.Gone(session).Contains(npc.Key), "on the scene once the quest is accepted");
        Assert.IsFalse(AreaUseScriptHost.NpcOff(session, snapshot.RuntimeMap, entity, flags));
    }

    // ARC-SCRIPT-1359: the Crash Site's Molochean agent (heartbeat 1717): with global flag 2323 set its whole heartbeat is admitted (set day and night standpoint, get location, run to) and starts the goal 74 run.
    [TestMethod, TestCategory("RealData")]
    public void The_crash_site_molochean_agent_s_heartbeat_1717_runs_whole_with_its_story_flag_and_starts_the_run_to_its_tile()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in heartbeat check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "Arcanum1-024-fixed"]), default);
        var snapshot = result.Area!.Snapshot;
        var agent = snapshot.Objects.Single(r => r.Type == 16 && AreaUseScriptHost.LoadedSlot(r, ScrPoint.Heartbeat) is { Script: 1717 });
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var walkers = new List<(string Npc, Arcanum.Simulation.Movement.CellCoord Cell, bool Run)>();
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null,
            ScriptWalk: (npc, cell, running) => { walkers.Add((npc, cell, running)); return "started"; }));
        var entity = AreaUseScriptHost.EntityId(agent);

        Assert.AreEqual(ScrOutcome.RunDefault, host.RunHeartbeat(agent, ScrPoint.Heartbeat, session.Rules.Scripts).Run!.Outcome, "no flag");
        Assert.AreEqual(0, walkers.Count);

        SetFlag(session, 2323);
        var run = host.RunHeartbeat(agent, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreNotEqual(AreaScriptedUseOutcome.Refused, run.Outcome, run.Detail);
        Assert.IsNotNull(AreaUseScriptHost.Standpoint(session, snapshot.RuntimeMap, entity, day: true), "the day standpoint");
        Assert.IsNotNull(AreaUseScriptHost.Standpoint(session, snapshot.RuntimeMap, entity, day: false), "the night standpoint");
        Assert.AreEqual(1, walkers.Count, "goal 74 started once");
        Assert.IsTrue(walkers[0].Run);
        Assert.AreEqual(entity, walkers[0].Npc);
    }
}
