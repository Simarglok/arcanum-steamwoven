using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-1164 (E5-b, ledger WO1–WO10): the world-object actions and conditions of set S37 through the use-script host over an invented content stack and map (no original data): set lock state and toggle open or
/// closed on a portal through the session's lock state, obj is open reading it, the blocked-sector list and the generators' block bits through the session, and create item into an NPC's inventory list. ARC-SCRIPT-1279 (ledger
/// WO14, WO16): transfer item, destroy item named, set written start and toggle item inventory display through the session's named-item move and destroy and its item field writes.</summary>
[TestClass]
public sealed partial class AreaWorldObjectScriptTests
{
    private const byte Triggerer = 0, Attachee = 1, Number = 3, PortalInVicinity = 19, Player = 21;
    private const int AtLineFlag = 2350;
    private const int PortalType = 1, NpcType = 16, SceneryType = 3, WrittenType = 13, GenericType = 14;
    private static readonly SessionItemKind Herb = new(SessionItemType.Food, 10061, 7001, 10061);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);

    private static AreaObjectRecord Row(int index, int type, int point, int script)
    {
        var fields = new List<AreaFieldValue>
        {
            new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(point, [0, 0, script])], null),
            new(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null),
        };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));
    private static (Clause, Clause, Clause) If(Clause condition, Clause onTrue, Clause onFalse) => (condition, onTrue, onFalse);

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

    private static readonly Clause RunDefault = new(ScrCatalogue.Action.ReturnRunDefault), SkipDefault = new(ScrCatalogue.Action.ReturnSkipDefault);

    // Scripts 840 to 849: lock and unlock, toggle (and the later open test), toggle and test, the sector toggle, the generator toggle, the negative sector, create item and a created gold pile.
    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-1164-");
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
            Write("scr/00840unlock.scr", Program(Do(new(ScrCatalogue.Action.SetLockState, (Attachee, -1), N(0))), Do(RunDefault)));
            Write("scr/00841lock.scr", Program(Do(new(ScrCatalogue.Action.SetLockState, (Attachee, -1), N(1))), Do(RunDefault)));
            Write("scr/00842toggle.scr", Program(Do(new(ScrCatalogue.Action.ToggleOpenClosed, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00843open.scr", Program(If(new(ScrCatalogue.Condition.ObjIsOpen, (Attachee, -1)), SkipDefault, RunDefault)));
            Write("scr/00844sector.scr", Program(Do(new(ScrCatalogue.Action.ToggleSectorBlocked, N(12), N(34))),
                If(new(ScrCatalogue.Condition.SectorIsBlocked, N(12), N(34)), SkipDefault, RunDefault)));
            Write("scr/00845generator.scr", Program(Do(new(ScrCatalogue.Action.ToggleMonsterGenerator, N(7))),
                If(new(ScrCatalogue.Condition.MonsterGenDisabled, N(7)), SkipDefault, RunDefault)));
            Write("scr/00846negative.scr", Program(Do(new(ScrCatalogue.Action.ToggleSectorBlocked, N(-2), N(5))), Do(RunDefault)));
            Write("scr/00847item.scr", Program(Do(new(ScrCatalogue.Action.CreateItem, N(10041), (Attachee, -1))), Do(RunDefault)));
            Write("scr/00848gold.scr", Program(Do(new(ScrCatalogue.Action.CreateItem, N(10042), (Attachee, -1))), Do(RunDefault)));
            // ARC-SCRIPT-2912: create item 10043 (a prototype with a get script) in the attachee.
            // ARC-SCRIPT-2910: the same item created in the player (the hero's pack).
            // ARC-SCRIPT-3597: create item 10041 in the player, then toggle the attachee's inventory display.
            // ARC-SCRIPT-3598: the player teleported, and the attachee (the item) teleported.
            Write("scr/00860away.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Player, -1), N(5076), N(5), N(6))), Do(RunDefault)));
            // ARC-SCRIPT-3602: global flag 40, then the player teleported, with run default or skip default.
            Write("scr/00862flagaway.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(40))), Do(new(ScrCatalogue.Action.Teleport, (Player, -1), N(5076), N(5), N(6))), Do(RunDefault)));
            Write("scr/00863awayskip.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Player, -1), N(5076), N(5), N(6))), Do(SkipDefault)));
            Write("scr/00861itemaway.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5076), N(5), N(6))), Do(RunDefault)));
            Write("scr/00859both.scr", Program(Do(new(ScrCatalogue.Action.CreateItem, N(10041), (Player, -1))), Do(new(ScrCatalogue.Action.ToggleItemInventoryDisplay, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00858heroscripted.scr", Program(Do(new(ScrCatalogue.Action.CreateItem, N(10043), (Player, -1))), Do(RunDefault)));
            Write("scr/00857scripted.scr", Program(Do(new(ScrCatalogue.Action.CreateItem, N(10043), (Attachee, -1))), Do(RunDefault)));
            Write("scr/00849touch.scr", Program(Do(new(ScrCatalogue.Action.TouchArt, N(1234))), Do(RunDefault)));
            // ARC-SCRIPT-1279: destroy item named 7001 from the attachee, transfer item 7001 from the attachee to the player, set written start 9 and toggle item inventory display of the attachee, set written start of a second item.
            Write("scr/00850destroy.scr", Program(Do(new(ScrCatalogue.Action.DestroyItemNamed, N(7001), (Attachee, -1))), Do(RunDefault)));
            Write("scr/00851transfer.scr", Program(Do(new(ScrCatalogue.Action.TransferItem, N(7001), (Attachee, -1), (Player, -1))), Do(RunDefault)));
            Write("scr/00852written.scr", Program(Do(new(ScrCatalogue.Action.SetWrittenStart, (Attachee, -1), N(9))), Do(RunDefault)));
            Write("scr/00853display.scr", Program(Do(new(ScrCatalogue.Action.ToggleItemInventoryDisplay, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00856transfertwice.scr", Program(Do(new(ScrCatalogue.Action.TransferItem, N(7001), (Attachee, -1), (Player, -1))), Do(new(ScrCatalogue.Action.TransferItem, N(7001), (Player, -1), (Attachee, -1))), Do(RunDefault)));
            Write("scr/00855destroytwice.scr", Program(Do(new(ScrCatalogue.Action.DestroyItemNamed, N(7001), (Attachee, -1))), Do(new(ScrCatalogue.Action.DestroyItemNamed, N(7001), (Attachee, -1))), Do(RunDefault)));
            Write("scr/00854twice.scr", Program(Do(new(ScrCatalogue.Action.ToggleItemInventoryDisplay, (Attachee, -1))), Do(new(ScrCatalogue.Action.ToggleItemInventoryDisplay, (Attachee, -1))), Do(RunDefault)));
            // ARC-SCRIPT-3607: the triggerer teleported; the triggerer uses the attachee (the item) on the player with the pick-locks skill; both; the player teleported.
            Write("scr/00870npcaway.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Triggerer, -1), N(5000), N(5), N(6))), Do(RunDefault)));
            Write("scr/00871npcskill.scr", Program(Do(new(ScrCatalogue.Action.UseItemWithSkill, (Triggerer, -1), (Attachee, -1), (Player, -1), N(14), N(5))), Do(RunDefault)));
            Write("scr/00872npcboth.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Triggerer, -1), N(5000), N(5), N(6))),
                Do(new(ScrCatalogue.Action.UseItemWithSkill, (Triggerer, -1), (Attachee, -1), (Player, -1), N(14), N(5))), Do(RunDefault)));
            Write("scr/00874killpc.scr", Program(Do(new(ScrCatalogue.Action.Kill, (Triggerer, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00873heroaway.scr", Program(Do(new(ScrCatalogue.Action.Teleport, (Player, -1), N(5076), N(5), N(6))), Do(RunDefault)));
            // ARC-SCRIPT-4358 (IAT11): 900 to 906, the item and world-object actions of a heartbeat run followed by the line that reads what they did (global flag 2350 is set when it reads the new state).
            var setFlag = new Clause(ScrCatalogue.Action.SetGlobalFlag, N(AtLineFlag));
            var nothing = new Clause(ScrCatalogue.Action.DoNothing);
            Write("scr/00900transferread.scr", Program(Do(new(ScrCatalogue.Action.TransferItem, N(7001), (Attachee, -1), (Player, -1))),
                If(new(ScrCatalogue.Condition.HasItemNamed, (Player, -1), N(7001)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00901destroyread.scr", Program(Do(new(ScrCatalogue.Action.DestroyItemNamed, N(7001), (Attachee, -1))),
                If(new(ScrCatalogue.Condition.HasItemNamed, (Attachee, -1), N(7001)), nothing, setFlag), Do(RunDefault)));
            Write("scr/00902createitemread.scr", Program(Do(new(ScrCatalogue.Action.CreateItem, N(10041), (Attachee, -1))),
                If(new(ScrCatalogue.Condition.HasItemNamed, (Attachee, -1), N(7001)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00903toggleread.scr", Program(Do(new(ScrCatalogue.Action.ToggleOpenClosed, (PortalInVicinity, -1))),
                If(new(ScrCatalogue.Condition.ObjIsOpen, (PortalInVicinity, -1)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00904lockkill.scr", Program(Do(new(ScrCatalogue.Action.SetLockState, (PortalInVicinity, -1), N(1))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00905createkill.scr", Program(Do(new(ScrCatalogue.Action.CreateObject, N(10041), (Attachee, -1))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4675: a sound and an eye candy before a change leave it applying at its line (906 a transfer, 907 a set faction, both read back).
            Write("scr/00906flagtransfer.scr", Program(Do(new(ScrCatalogue.Action.PlaySound, N(5))), Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(30), (Attachee, -1))),
                Do(new(ScrCatalogue.Action.TransferItem, N(7001), (Attachee, -1), (Player, -1))), If(new(ScrCatalogue.Condition.HasItemNamed, (Player, -1), N(7001)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00907faction.scr", Program(Do(new(ScrCatalogue.Action.PlaySound, N(5))), Do(new(ScrCatalogue.Action.SetFaction, (Attachee, -1), N(3))),
                Do(new(ScrCatalogue.Action.GetFaction, (Attachee, -1), ((byte)ScrValueKind.LocalVariable, 0))), If(new(ScrCatalogue.Condition.Equal, ((byte)ScrValueKind.LocalVariable, 0), N(3)), setFlag, nothing), Do(RunDefault)));
            // ARC-SCRIPT-4359 (IAT13): 910 to 918, the flag, variable, story, quest, rumor, gold and slot writes of a heartbeat run, each followed by the line that reads what it did (global flag 2350 is set when it reads the new state).
            const byte GlobalVar = (byte)ScrValueKind.GlobalVariable, Local = (byte)ScrValueKind.LocalVariable;
            Write("scr/00910flagkill.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2351))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00911flagread.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2352))), If(new(ScrCatalogue.Condition.GlobalFlag, N(2352)), new(ScrCatalogue.Action.Assign, (GlobalVar, 5), N(7)), nothing),
                If(new(ScrCatalogue.Condition.Equal, (GlobalVar, 5), N(7)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00912storyread.scr", Program(Do(new(ScrCatalogue.Action.SetStoryState, N(5))), Do(new(ScrCatalogue.Action.GetStoryState, (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(5)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00913questread.scr", Program(Do(new(ScrCatalogue.Action.SetPcQuestState, (Player, -1), N(1016), N(2))),
                If(new(ScrCatalogue.Condition.PcQuestState, (Player, -1), N(1016), N(2)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00914rumorread.scr", Program(Do(new(ScrCatalogue.Action.SetRumor, N(1100), (Player, -1))),
                If(new(ScrCatalogue.Condition.RumorKnown, (Player, -1), N(1100)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00915goldread.scr", Program(Do(new(ScrCatalogue.Action.AdjustGold, (Player, -1), N(-10))),
                If(new(ScrCatalogue.Condition.HasGold, (Player, -1), N(385)), nothing, setFlag), Do(RunDefault)));
            Write("scr/00916slotkill.scr", Program(Do(new(ScrCatalogue.Action.ChangeScript, (PortalInVicinity, -1), N(ScrPoint.Use), N(999))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            // 918: a once-guard local flag, a flag write, then a queue slide the heartbeat host refuses; 919 and 920: a PC variable and a PC flag (the hero's, focus kind 21) written before a kill.
            Write("scr/00918refused.scr", Program(Do(new(ScrCatalogue.Action.SetLocalFlag, N(0))), Do(setFlag), Do(new(ScrCatalogue.Action.QueueSlide, N(1))), Do(RunDefault)));
            Write("scr/00919pcvarkill.scr", Program(Do(new(ScrCatalogue.Action.Assign, ((byte)ScrValueKind.PcVariable, (21 << 16) | 3), N(9))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00920pcflagkill.scr", Program(Do(new(ScrCatalogue.Action.Assign, ((byte)ScrValueKind.PcFlag, (21 << 16) | 4), N(1))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00917variablekill.scr", Program(Do(new(ScrCatalogue.Action.Assign, (GlobalVar, 6), N(3))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4360 (IAT14): 930 to 937, damage, heal, attack and add effect of a heartbeat run followed by the line that shows the order (global flag 2353 is the marker a hook reads).
            var marker = new Clause(ScrCatalogue.Action.SetGlobalFlag, N(2353));
            Write("scr/00930damageflag.scr", Program(Do(new(ScrCatalogue.Action.Damage, (Attachee, -1), N(5), N(0))), Do(marker), Do(RunDefault)));
            Write("scr/00931damagekill.scr", Program(Do(new(ScrCatalogue.Action.Damage, (Attachee, -1), N(5), N(0))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00932healflag.scr", Program(Do(new(ScrCatalogue.Action.HealHitPoints, (Player, -1), N(3))), Do(marker), Do(RunDefault)));
            Write("scr/00933attackflag.scr", Program(Do(new(ScrCatalogue.Action.Attack, (Player, -1), (Attachee, -1))), Do(marker), Do(RunDefault)));
            Write("scr/00934effectkill.scr", Program(Do(new(ScrCatalogue.Action.AddEffect, (Player, -1), N(5), N(5))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00935damageeffect.scr", Program(Do(new(ScrCatalogue.Action.Damage, (Attachee, -1), N(5), N(0))), Do(new(ScrCatalogue.Action.AddEffect, (Player, -1), N(5), N(5))), Do(RunDefault)));
            Write("scr/00936healfatigueflag.scr", Program(Do(new(ScrCatalogue.Action.HealFatigue, (Player, -1), N(3))), Do(marker), Do(RunDefault)));
            Write("scr/00937effectdamage.scr", Program(Do(new(ScrCatalogue.Action.AddEffect, (Player, -1), N(5), N(5))), Do(new(ScrCatalogue.Action.Damage, (Attachee, -1), N(5), N(0))), Do(RunDefault)));
            // 938: a damage, then the attachee's hit points read into L4 (15 when the damage came first), flag 2350 when so. 939: an unresistable damage then the marker. 940: heal poison then the marker. 941: add effect, remove effect, then a kill.
            Write("scr/00938damageread.scr", Program(Do(new(ScrCatalogue.Action.Damage, (Attachee, -1), N(5), N(0))), Do(new(ScrCatalogue.Action.GetHitPoints, (Attachee, -1), (Local, 4), (Local, 5))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 4), N(15)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00939unresistable.scr", Program(Do(new(ScrCatalogue.Action.DamageUnresistable, (Attachee, -1), N(5), N(0))), Do(marker), Do(RunDefault)));
            Write("scr/00940healpoison.scr", Program(Do(new(ScrCatalogue.Action.HealPoison, (Attachee, -1), N(2))), Do(marker), Do(RunDefault)));
            Write("scr/00941addremove.scr", Program(Do(new(ScrCatalogue.Action.AddEffect, (Player, -1), N(5), N(5))), Do(new(ScrCatalogue.Action.RemoveEffect, (Player, -1), N(5))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4364 (IAT15): 950 to 954, adjust stat of a heartbeat run: the hero's alignment then a read of it (flag 2350 when it reads the adjusted 100), then a story write and a kill, an NPC's alignment twice then a kill,
            // and a flag write before and a damage after it.
            Write("scr/00950adjustread.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.GetStat, N(19), (Player, -1), (Local, 6))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 6), N(100)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00951adjuststorykill.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.SetStoryState, N(5))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00952npcadjust.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Attachee, -1), N(300))), Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Attachee, -1), N(50))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            Write("scr/00953flagadjustkill.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2354))), Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2355))), Do(new(ScrCatalogue.Action.Kill, (Attachee, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4380 (IAT22): 956, an examine script guarded by its own local flag 1: run default when it is set, otherwise set it, adjust the hero's alignment by -200 and queue a slide (refused in an item run).
            Write("scr/00956guarded.scr", Program(If(new(ScrCatalogue.Condition.LocalFlag, N(1)), RunDefault, new Clause(ScrCatalogue.Action.DoNothing)), Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))),
                Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.QueueSlide, N(1))), Do(RunDefault)));
            // ARC-SCRIPT-4377 (review): 957, an examine script guarded by local flag 1 like 956, whose adjust is followed by a call-ex with a point that does not exist (the dispatch ends, no failure).
            Write("scr/00957stoppedguarded.scr", Program(If(new(ScrCatalogue.Condition.LocalFlag, N(1)), RunDefault, new Clause(ScrCatalogue.Action.DoNothing)), Do(new(ScrCatalogue.Action.SetLocalFlag, N(1))),
                Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.CallScriptEx, (Attachee, -1), N(99), N(0), (Player, -1))), Do(RunDefault)));
            Write("scr/00954adjustrefused.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.QueueSlide, N(1))), Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-50))), Do(RunDefault)));
            // ARC-SCRIPT-4372 (IAT19): 955, the item-use run's own kill: adjust stat, story write, then a kill of the extra object (the item cursor's target).
            Write("scr/00955adjuststorykillextra.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-200))), Do(new(ScrCatalogue.Action.SetStoryState, N(5))), Do(new(ScrCatalogue.Action.Kill, ((byte)12, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4395 (IAT23): the hero's equipment moves. 961 adjusts the hero's alignment by -100; 962 reads it and sets the flag when it reads 200 (from 300 after one 961); 963 reads the hero's vitals and sets the flag when the
            // maximum is at least 1; 964 adjusts by -50 and queues a slide (refused in an item run); 966 adjusts by +10.
            Write("scr/00961alignminus100.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-100))), Do(RunDefault)));
            Write("scr/00962readalign200.scr", Program(Do(new(ScrCatalogue.Action.GetStat, N(19), (Player, -1), (Local, 6))), If(new(ScrCatalogue.Condition.Equal, (Local, 6), N(200)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00963readvitals.scr", Program(Do(new(ScrCatalogue.Action.GetHitPoints, (Player, -1), (Local, 4), (Local, 5))), If(new(ScrCatalogue.Condition.LessOrEqual, N(1), (Local, 5)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00964adjustslide.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-50))), Do(new(ScrCatalogue.Action.QueueSlide, N(1))), Do(RunDefault)));
            Write("scr/00967destroyself.scr", Program(Do(new(ScrCatalogue.Action.DestroyItemNamed, N(7012), (Player, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4396 (IAT22): 968, a recipient's transfer script (point 32): adjust by -100, then run default.
            Write("scr/00968gateminus100.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-100))), Do(RunDefault)));
            // ARC-SCRIPT-4397 (IAT25): 969, a created item's get script that adjusts by -100 and skips the default; 970 adjusts by -100, creates a Herb for the PC and runs default.
            Write("scr/00969getskip.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-100))), Do(SkipDefault)));
            Write("scr/00970getcreate.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(-100))), Do(new(ScrCatalogue.Action.CreateItem, N(10041), (Player, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4449 (IAT27): 971 sets the flag when the PC still has 500 coins (an insert-item before the pile changed); 972 sets it when the PC has no coin (a remove-item after the source was changed).
            Write("scr/00971hasgold500.scr", Program(If(new(ScrCatalogue.Condition.HasGold, (Player, -1), N(500)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00972hasnogold.scr", Program(If(new(ScrCatalogue.Condition.HasGold, (Player, -1), N(1)), nothing, setFlag), Do(RunDefault)));
            // ARC-SCRIPT-4411 (IAT36): 975 puts the strength effect (number 221, +1 strength) on the triggerer; 976 reads the triggerer's strength and sets the flag when it reads 9 (8 stored and the effect).
            Write("scr/00975addstrength.scr", Program(Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, -1), N(221), N(5))), Do(RunDefault)));
            Write("scr/00976readstrength9.scr", Program(Do(new(ScrCatalogue.Action.GetStat, N(0), (Triggerer, -1), (Local, 6))), If(new(ScrCatalogue.Condition.Equal, (Local, 6), N(9)), setFlag, nothing), Do(RunDefault)));
            // 977 sets global flag 2353 and 978 sets the at-line flag when it reads that flag set (an NPC wearer's run meets the hero as another object, so the hero's alignment is no channel here).
            Write("scr/00977setflag2353.scr", Program(Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2353))), Do(RunDefault)));
            Write("scr/00978readflag2353.scr", Program(If(new(ScrCatalogue.Condition.GlobalFlag, N(2353)), setFlag, nothing), Do(RunDefault)));
            // ARC-SCRIPT-4478 (IAT34): 973 damages the hero (the wield off of installed script 30077 does); 979 sets the flag when the hero's alignment reads 100.
            Write("scr/00973damagehero.scr", Program(Do(new(ScrCatalogue.Action.Damage, (Player, -1), N(1), N(0))), Do(RunDefault)));
            Write("scr/00979readalign100.scr", Program(Do(new(ScrCatalogue.Action.GetStat, N(19), (Player, -1), (Local, 6))), If(new(ScrCatalogue.Condition.Equal, (Local, 6), N(100)), setFlag, nothing), Do(RunDefault)));
            // ARC-SCRIPT-4442 (IAT39): 980, a remove-item script that destroys its own item (name 7014).
            Write("scr/00980destroyself14.scr", Program(Do(new(ScrCatalogue.Action.DestroyItemNamed, N(7014), (Player, -1))), Do(RunDefault)));
            // ARC-SCRIPT-4500 (IAT40): 985 sets the flag when the triggerer no longer has the item named 7022 (the walk took it out and dropped it before this item's turn); 986 sets it when the triggerer follows the PC no more (the party links go before the walk).
            // ARC-SCRIPT-4495 (IAT38): 990 and 991 each print their own dialog line 1 (type 4) and play their own script eye candy (30, 31) on the triggerer, then run default.
            Write("scr/00990printeye.scr", Program(Do(new(ScrCatalogue.Action.PrintLine, N(1), N(4))), Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(30), (Triggerer, 0))), Do(RunDefault)));
            Write("dlg/00990printeye.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{The old blade fades.}{}{}{}{}{}"));
            Write("scr/00991printeye.scr", Program(Do(new(ScrCatalogue.Action.PrintLine, N(1), N(4))), Do(new(ScrCatalogue.Action.PlayScriptEyeCandy, N(31), (Triggerer, 0))), Do(RunDefault)));
            Write("dlg/00991printeye.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{The new blade hums.}{}{}{}{}{}"));
            Write("scr/00985lacks7022.scr", Program(If(new(ScrCatalogue.Condition.HasItemNamed, (Triggerer, -1), N(7022)), nothing, setFlag), Do(RunDefault)));
            Write("scr/00986notfollowing.scr", Program(If(new(ScrCatalogue.Condition.FollowingPc, (Triggerer, -1), (Player, -1)), nothing, setFlag), Do(RunDefault)));
            // ARC-SCRIPT-4485 (IAT46): 992 sets the flag when the triggerer holds the item named 7022 (a question about the wearer's items, which a planned run cannot answer mid-move).
            // ARC-SCRIPT-4643: the wield-on of installed script 30155 in short (ledger TZ32): three add effects on the wearer, causes item, race (0), item.
            Write("scr/00998racecause.scr", Program(Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, -1), N(240), N(5))), Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, -1), N(245), N(0))), Do(new(ScrCatalogue.Action.AddEffect, (Triggerer, -1), N(237), N(5))), Do(RunDefault)));
            Write("scr/00992holds7022.scr", Program(If(new(ScrCatalogue.Condition.HasItemNamed, (Triggerer, -1), N(7022)), setFlag, nothing), Do(RunDefault)));
            Write("scr/00966alignplus10.scr", Program(Do(new(ScrCatalogue.Action.AdjustStat, N(19), (Player, -1), N(10))), Do(RunDefault)));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaScriptWorld World(Func<ScrObjectRef, AreaScriptOpenable?>? openable = null) => new(() => null, _ => false, number => number switch
    {
        10041 => new AreaPrototypeItem(Herb, 0x1234, new(1)),
        10042 => new AreaPrototypeItem(new(SessionItemType.Gold, 10042, 7002, 10042), 0x1234, new(1)),
        10043 => new AreaPrototypeItem(new(SessionItemType.Food, 10063, 7003, 10063), 0x1234, new(1)) { Scripts = [new(SessionScriptPoint.Get, AreaAiShotTests.PickupScripts.ScriptNumber, 0, 0)] },
        10044 => new AreaPrototypeItem(new(SessionItemType.Ammo, 10064, 7004, 10064), 0x1234, new(1)) { Ammo = (1, 12) },
        _ => null,
    }, () => null, Openable: openable);

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, AreaScriptWorld? world, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, world ?? World());

    // A door of five frames in the map: the facts the viewer's portals give the host. The lock flags bit 1 is locked.
    private static Func<ScrObjectRef, AreaScriptOpenable?> Door(AreaObjectRecord row, int flags = 0) => obj => obj.Code == AreaUseScriptHost.EntityId(row)
        ? new(new(new(1), obj.Code), new(OpenableKind.Portal, flags, 0, 0), new PortalArt(true, 0, 5), 5) : null;

    private static AreaObjectRecord Gate(int script) => Row(1, PortalType, ScrPoint.Use, script);

    [TestMethod]
    public void The_lock_actions_write_the_sessions_lock_state_of_a_portal()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var door = Gate(840);
            var facts = Door(door, flags: LockRules.LockedBit)(new(1, AreaUseScriptHost.EntityId(door)))!;
            Assert.IsTrue(session.QueryOpenable(facts.Openable, facts.Baseline).Locked, "locked at T0");
            var unlocked = Host(session, content, World(Door(door, LockRules.LockedBit)), door).Run(door, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, unlocked.Outcome, unlocked.Detail);
            Assert.IsFalse(session.QueryOpenable(facts.Openable, facts.Baseline).Locked, "unlocked by the script");

            var again = Gate(841);
            var locked = Host(session, content, World(Door(again)), again).Run(again, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, locked.Outcome, locked.Detail);
            var lockedFacts = Door(again)(new(1, AreaUseScriptHost.EntityId(again)))!;
            Assert.IsTrue(session.QueryOpenable(lockedFacts.Openable, lockedFacts.Baseline).Locked, "locked by the script");
        });
    }

    [TestMethod]
    public void The_open_toggle_steps_a_portal_to_its_last_frame_and_back_and_obj_is_open_reads_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var door = Gate(842);
            var facts = Door(door)(new(1, AreaUseScriptHost.EntityId(door)))!;
            var world = World(Door(door));
            Assert.AreEqual(0, session.QueryOpenable(facts.Openable, facts.Baseline).Frame);
            var opened = Host(session, content, world, door).Run(door, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, opened.Outcome, opened.Detail);
            Assert.AreNotEqual(0, session.QueryOpenable(facts.Openable, facts.Baseline).Frame, "open");
            Assert.IsTrue(session.QueryOpenable(facts.Openable, facts.Baseline).Open);
            // obj is open: the condition script (the same door's entity, another script) skips the default for an open door only.
            var sameDoor = Row(1, PortalType, ScrPoint.Use, 843);
            var run = Host(session, content, World(Door(sameDoor)), sameDoor).Run(sameDoor, session.Rules.Scripts);
            Assert.AreEqual(ScrOutcome.SkipDefault, run.Run!.Outcome, "open");
            var closed = Row(1, PortalType, ScrPoint.Use, 842);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, World(Door(closed)), closed).Run(closed, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, session.QueryOpenable(facts.Openable, facts.Baseline).Frame, "toggled back to closed");
            Assert.AreEqual(ScrOutcome.RunDefault, Host(session, content, World(Door(sameDoor)), sameDoor).Run(sameDoor, session.Rules.Scripts).Run!.Outcome, "closed");
        });
    }

    [TestMethod]
    public void Without_the_portals_facts_the_lock_and_open_actions_are_left_unapplied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var door = Gate(842);
            var version = session.Version;
            var run = Host(session, content, World(null), door).Run(door, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, run.Outcome);
            Assert.AreEqual(version, session.Version, "nothing applied");
        });
    }

    [TestMethod]
    public void A_toggle_of_the_blocked_sector_list_writes_the_session_and_its_condition_reads_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 844);
            var host = Host(session, content, null, npc);
            Assert.IsFalse(session.QuerySectorBlocked(new(1), 12, 34));
            var first = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, first.Outcome, first.Detail);
            Assert.AreEqual(ScrOutcome.SkipDefault, first.Run!.Outcome, "blocked after the toggle, as the run reads it");
            Assert.IsTrue(session.QuerySectorBlocked(new(1), 12, 34));
            CollectionAssert.AreEqual(new[] { (12, 34) }, session.QueryBlockedSectors(new(1)).ToArray());
            Assert.IsFalse(session.QuerySectorBlocked(new(2), 12, 34), "the list is the map's");
            var second = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(ScrOutcome.RunDefault, second.Run!.Outcome);
            Assert.IsFalse(session.QuerySectorBlocked(new(1), 12, 34), "taken off again");
            Assert.AreEqual(0, session.QueryBlockedSectors(new(1)).Count);
        });
    }

    [TestMethod]
    public void A_sector_with_a_negative_number_leaves_the_run_unapplied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 846);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual(0, session.QueryBlockedSectors(new(1)).Count);
        });
    }

    [TestMethod]
    public void A_toggle_of_the_generator_block_writes_the_counter_table_and_its_condition_reads_it()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 845);
            var host = Host(session, content, null, npc);
            Assert.IsFalse(session.QueryGeneratorSlot(7)!.Value.Blocked);
            Assert.AreEqual(ScrOutcome.SkipDefault, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Run!.Outcome);
            Assert.IsTrue(session.QueryGeneratorSlot(7)!.Value.Blocked);
            Assert.AreEqual(ScrOutcome.RunDefault, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Run!.Outcome);
            Assert.IsFalse(session.QueryGeneratorSlot(7)!.Value.Blocked, "the second toggle clears it");
        });
    }

    [TestMethod]
    public void Create_item_puts_a_new_item_into_the_npcs_inventory_list()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 847);
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(entity, SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(GameSessionDisposition.Changed, host.LastCreatedItem!.Value.Disposition);
            var held = session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items;
            Assert.AreEqual(1, held.Count);
            Assert.AreEqual(Herb, held[0].Facts.Kind);
        });
    }

    // ARC-COMBAT-1878 (ledger TT5): the device a follower's expert disarm makes is made in the follower's own pack.
    [TestMethod]
    public void A_prototype_item_for_an_npc_goes_into_its_own_pack_and_an_unknown_prototype_makes_nothing()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 847);
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(entity, SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
            var host = Host(session, content, null, npc);
            var check = new SessionInsertCheck(_ => SessionInsertVerdict.Accepted);
            Assert.IsNull(host.GiveNpcPrototypeItem(entity, 99999, check), "no item data: no device");
            var given = host.GiveNpcPrototypeItem(entity, 10041, check)!.Value;
            Assert.AreEqual(GameSessionDisposition.Changed, given.Disposition, given.Failure.ToString());
            Assert.AreEqual(Herb, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Single().Facts.Kind, "the follower's own pack, not the hero's");
            Assert.AreEqual(0, session.QueryPcInventory().Count, "nothing reached the hero's pack");
            // ARC-TECHNOLOGY-5494: an ammunition device comes with its prototype's type and units, for the follower and for the hero.
            var shots = host.GiveNpcPrototypeItem(entity, 10044, check)!.Value;
            Assert.AreEqual(new SessionAmmoRecord(shots.Item!, 1, 12), session.QueryAmmo(shots.Item!));
            using var heroes = ConversationSessionFixture.CreateWithHero();
            var own = new AreaUseScriptHost(heroes, 1, [], [], content, World()).GiveHeroPrototypeItem(10044, _ => SessionInsertVerdict.Accepted)!.Value;
            Assert.AreEqual(new SessionAmmoRecord(own.Item!, 1, 12), heroes.QueryAmmo(own.Item!), own.Failure.ToString());
            Assert.AreEqual(GameSessionFailure.InsertRefused, host.GiveNpcPrototypeItem(entity, 10041, new SessionInsertCheck(_ => SessionInsertVerdict.NoRoom))!.Value.Failure, "a pack that refuses keeps the device out");
        });
    }

    // ARC-SCRIPT-2912 (ledger TQ19): an item a script creates in an NPC's list runs its prototype's get script with the NPC as the triggerer; a skip default keeps it out, and with no item script host the run is refused at the plan.
    [TestMethod]
    public void Create_item_in_an_npc_runs_the_new_items_get_script_and_a_skip_default_keeps_it_out()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 857);
            var entity = AreaUseScriptHost.EntityId(npc);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(entity, SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no item script host: refused before anything applies");
            Assert.AreEqual(0, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Count);
            var refusing = new AreaAiShotTests.PickupScripts { Point = SessionScriptPoint.Get, Program = AreaAiShotTests.PickupScripts.Make(skip: true) };
            var refused = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = refusing };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, refused.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual((GameSessionFailure.InsertRefused, (int?)SessionScriptPoint.Get), (refused.LastCreatedItem!.Value.Failure, refused.LastCreatedItem.Value.DeclinedBy));
            Assert.AreEqual(0, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Count, "the get script's skip default keeps the item out");
            var allowing = new AreaAiShotTests.PickupScripts { Point = SessionScriptPoint.Get, Program = AreaAiShotTests.PickupScripts.Make(skip: false) };
            var taken = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = allowing };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, taken.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual((GameSessionDisposition.Changed, SessionScriptPoint.Get), (taken.LastCreatedItem!.Value.Disposition, taken.LastCreatedItem.Value.Scripts.Single().Point));
            Assert.AreEqual(1, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Count);
        });
    }

    // ARC-SCRIPT-2910 (ledger TQ19): an item a script creates for the hero (and the trap device) runs its prototype's get script with the hero as the triggerer; a skip default leaves it on the hero's tile, and with no item script host the run is refused at the plan.
    [TestMethod]
    public void Create_item_for_the_hero_runs_the_new_items_get_script_and_a_skip_default_leaves_it_on_the_tile()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 858);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome, "no item script host: refused before anything applies");
            Assert.AreEqual(0, session.QueryPcInventory().Count);
            var refusing = new AreaAiShotTests.PickupScripts { Point = SessionScriptPoint.Get, Program = AreaAiShotTests.PickupScripts.Make(skip: true) };
            var refused = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = refusing };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, refused.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual((GameSessionDisposition.Changed, (int?)SessionScriptPoint.Get), (refused.LastCreatedItem!.Value.Disposition, refused.LastCreatedItem.Value.DeclinedBy));
            Assert.AreEqual(0, session.QueryPcInventory().Count, "the get script's skip default keeps the item out of the pack");
            Assert.AreEqual(0, session.TakeItemRefusalReceipts().Count, "ARC-SCRIPT-3957: a declining get script has no message");
            var overloaded = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = new AreaAiShotTests.PickupScripts { Point = SessionScriptPoint.Get, Program = AreaAiShotTests.PickupScripts.Make(skip: false) }, InsertCheck = _ => SessionInsertVerdict.TooHeavy };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, overloaded.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            CollectionAssert.AreEqual(new[] { new SessionItemRefusalReceipt(GameSessionOwner.TooHeavyMessage) }, session.TakeItemRefusalReceipts().ToArray(), "a script's create item the hero cannot take");
            var allowing = new AreaAiShotTests.PickupScripts { Point = SessionScriptPoint.Get, Program = AreaAiShotTests.PickupScripts.Make(skip: false) };
            var taken = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = allowing };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, taken.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual((GameSessionDisposition.Changed, SessionScriptPoint.Get), (taken.LastCreatedItem!.Value.Disposition, taken.LastCreatedItem.Value.Scripts.Single().Point));
            Assert.AreEqual((SessionInsertVerdict?)SessionInsertVerdict.Accepted, taken.LastCreatedItem.Value.Verdict, "taken by the hero: " + session.QueryObject(taken.LastCreatedItem.Value.Item!)?.Place);
            var device = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { ItemScripts = allowing }.GiveHeroPrototypeItem(10043, _ => SessionInsertVerdict.Accepted)!.Value;
            Assert.AreEqual(SessionScriptPoint.Get, device.Scripts.Single().Point, "the trap device runs its get script too");
        });
    }

    [TestMethod]
    public void Create_item_of_gold_or_for_an_npc_with_no_list_is_left_unapplied_and_touch_art_is_a_no_op()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var rules = session.Rules.Scripts;
            var gold = Row(2, NpcType, ScrPoint.Heartbeat, 848);
            var goldEntity = AreaUseScriptHost.EntityId(gold);
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), new SessionMapInventorySeed([new(goldEntity, SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, gold).RunHeartbeat(gold, ScrPoint.Heartbeat, rules).Outcome, "gold is not modelled");
            var listless = Row(3, NpcType, ScrPoint.Heartbeat, 847);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, Host(session, content, null, listless).RunHeartbeat(listless, ScrPoint.Heartbeat, rules).Outcome, "no inventory list");
            var touch = Row(4, NpcType, ScrPoint.Heartbeat, 849);
            var version = session.Version;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, touch).RunHeartbeat(touch, ScrPoint.Heartbeat, rules).Outcome);
            Assert.AreEqual(version, session.Version, "touch art changes nothing");
        });
    }

    [TestMethod]
    public void The_hosts_sets_hold_the_world_object_commands_they_apply()
    {
        foreach (var set in new[] { AreaUseScriptHost.Admission })
        {
            foreach (var action in ScrAdmissionSet.WorldObjectHostActions) Assert.IsTrue(set.Actions.Contains(action), $"{set.Id}: action {action}");
            foreach (var condition in ScrAdmissionSet.WorldObjectConditions) Assert.IsTrue(set.Conditions.Contains(condition), $"{set.Id}: condition {condition}");
            // ARC-SCRIPT-1279: every action of the slice has a host now.
            CollectionAssert.AreEquivalent(ScrAdmissionSet.WorldObjectActions.ToArray(), ScrAdmissionSet.WorldObjectHostActions.ToArray());
        }
    }

    private static SessionItemFacts ItemFacts(SessionItemType type, int name, int location = 0, int[]? scriptPoints = null) => new(new(type, 1000 + name, name, 30000 + name), 5, 0, location, null, scriptPoints ?? []);

    // An NPC holding two items (a ring named 7001, a sword named 7002) in a seed of map 1.
    private static string SeedNpc(GameSessionOwner session, AreaObjectRecord npc, int ringLocation = 0, int[]? ringScriptPoints = null)
    {
        var entity = AreaUseScriptHost.EntityId(npc);
        var seed = new SessionMapInventorySeed([new(entity, SessionHolderKind.Npc, false, false, [], ["ring", "sword"])],
            [new("ring", ItemFacts(SessionItemType.Armor, 7001, ringLocation, ringScriptPoints), null), new("sword", ItemFacts(SessionItemType.Weapon, 7002), null)]);
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(1), seed).Failure);
        return entity;
    }

    [TestMethod]
    public void Destroy_item_named_deletes_the_first_item_of_the_holders_list_with_the_name()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 850);
            var entity = SeedNpc(session, npc);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual((GameSessionDisposition.Changed, "ring"), (host.LastNamedItem!.Value.Disposition, host.LastNamedItem.Value.Item));
            Assert.IsTrue(session.IsItemDestroyed("ring"));
            CollectionAssert.AreEqual(new[] { "sword" }, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Select(item => item.Entity).ToArray());
            // The run again finds no such item and changes nothing.
            var version = session.Version;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            Assert.AreEqual((GameSessionDisposition.NoChange, version), (host.LastNamedItem!.Value.Disposition, session.Version));
        });
    }

    // ARC-SCRIPT-4370 (IAT17): a use run applies each at its line against the state the earlier line left (it collected them and was refused before), so the same two actions run in order (the second finds no item left).
    [TestMethod]
    public void Two_item_actions_on_one_holder_and_name_of_a_use_run_apply_in_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Use, 855);
            var entity = SeedNpc(session, npc);
            var run = Host(session, content, null, npc).Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, run.Run!.Effects.ObjectStates.Count);
            CollectionAssert.AreEqual(new[] { "sword" }, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Select(item => item.Entity).ToArray(), "the first destroy took the ring, the second found none");
        });
    }

    // ARC-SCRIPT-4358: a heartbeat run applies each at its line against the state the earlier line left, so the same two actions run in order (the second finds no item left).
    [TestMethod]
    public void Two_item_actions_on_one_holder_and_name_of_a_heartbeat_run_apply_in_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 855);
            var entity = SeedNpc(session, npc);
            var run = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(0, run.Run!.Effects.ObjectStates.Count);
            CollectionAssert.AreEqual(new[] { "sword" }, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Select(item => item.Entity).ToArray(), "the first destroy took the ring, the second found none");
        });
    }

    [TestMethod]
    public void A_transfer_and_its_reverse_of_one_item_name_of_a_use_run_apply_in_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Use, 856);
            var entity = SeedNpc(session, npc);
            var run = Host(session, content, null, npc).Run(npc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == "ring"), "the ring went to the hero and came back");
            Assert.IsTrue(session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Any(item => item.Entity == "ring"));
        });
    }

    [TestMethod]
    public void A_transfer_and_its_reverse_of_one_item_name_of_a_heartbeat_run_apply_in_order()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 856);
            var entity = SeedNpc(session, npc);
            var run = Host(session, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.IsFalse(session.QueryPcInventory().Any(item => item.Entity == "ring"), "the ring went to the hero and came back");
            Assert.IsTrue(session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Any(item => item.Entity == "ring"));
        });
    }

    [TestMethod]
    public void Transfer_item_moves_the_first_named_item_from_the_attachee_to_the_player()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 851);
            var entity = SeedNpc(session, npc);
            var host = Host(session, content, null, npc);
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual((GameSessionDisposition.Changed, "ring"), (host.LastNamedItem!.Value.Disposition, host.LastNamedItem.Value.Item));
            Assert.IsTrue(session.QueryPcInventory().Any(item => item.Entity == "ring"), "the hero holds it now");
            CollectionAssert.AreEqual(new[] { "sword" }, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Select(item => item.Entity).ToArray());
            Assert.IsFalse(session.IsItemDestroyed("ring"));
        });
    }

    [TestMethod]
    public void A_transfer_the_insert_check_declines_leaves_the_item_and_the_run_goes_on_and_a_worn_item_leaves_the_run_unapplied()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 851);
            var entity = SeedNpc(session, npc);
            var host = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { InsertCheck = _ => SessionInsertVerdict.NoRoom };
            var run = host.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(GameSessionFailure.InsertRefused, host.LastNamedItem!.Value.Failure);
            Assert.AreEqual(2, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Count, "nothing moved");

            using var other = ConversationSessionFixture.CreateWithHero();
            SeedNpc(other, npc, ringLocation: 1006);
            var version = other.Version;
            var worn = Host(other, content, null, npc).RunHeartbeat(npc, ScrPoint.Heartbeat, other.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, worn.Outcome, "a worn item's move would run the wield-off events the session does not");
            Assert.AreEqual(version, other.Version, "nothing applied");
        });
    }

    // ARC-MAGIC-2356: an item script host whose insert-item script for the ring is a run the session cannot apply (an effect it has no definition of).
    private sealed class RefusingInsertHost : ISessionItemScriptHost
    {
        private const int InsertScript = 703;
        private static readonly ScrProgram Refusing = ScrProgram.Read(Program(Do(new(ScrCatalogue.Action.AddEffect, (0, 0), N(999), N(5))))).Program!;

        public ScrSlot? Slot(ScrObjectRef attachee, int point) => attachee.Code == "ring" && point == SessionScriptPoint.InsertItem ? new ScrSlot(InsertScript, 0, 0) : null;
        public ScrScriptLookup Script(int number) => number == InsertScript ? ScrScriptLookup.Of(Refusing) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => false;
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new(1, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, "line", "test");
    }

    // ARC-MAGIC-2356 (leftover of ARC-MAGIC-2266): the host passes its real insert check and its item script host to the session's transfer plan, whose dry run asks that check.
    [TestMethod]
    public void A_transfer_the_real_insert_check_declines_is_not_refused_for_an_insert_item_script_the_session_cannot_apply()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(2, NpcType, ScrPoint.Heartbeat, 851);
            var entity = SeedNpc(session, npc, ringScriptPoints: [SessionScriptPoint.InsertItem]);
            // The check declines before the insert-item run: the plan does not refuse the calling script, the move declines and the run goes on.
            var declining = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { InsertCheck = _ => SessionInsertVerdict.NoRoom, ItemScripts = new RefusingInsertHost() };
            var run = declining.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run.Outcome, run.Detail);
            Assert.AreEqual(GameSessionFailure.InsertRefused, declining.LastNamedItem!.Value.Failure);
            Assert.AreEqual(2, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Count, "nothing moved");

            // ARC-SCRIPT-4094 (IAT50): the plan runs no item script, so an accepting check moves the item and the insert-item run the session cannot apply is met at its line: the move stays, its failure named, and the run goes on.
            var accepting = new AreaUseScriptHost(session, 1, [npc], [], content, World()) { InsertCheck = _ => SessionInsertVerdict.Accepted, ItemScripts = new RefusingInsertHost() };
            var moved = accepting.RunHeartbeat(npc, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, moved.Outcome, moved.Detail);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (accepting.LastNamedItem!.Value.Disposition, accepting.LastNamedItem!.Value.Failure));
            Assert.AreEqual(1, session.QueryMapInventory(new(1))!.Holders.Single(h => h.Entity == entity).Items.Count, "the item moved before its insert-item script");
        });
    }

    [TestMethod]
    public void Set_written_start_and_toggle_display_write_the_item_fields_of_an_item_row_only()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var rules = session.Rules.Scripts;
            var note = Row(1, WrittenType, ScrPoint.Use, 852);
            var noteEntity = AreaUseScriptHost.EntityId(note);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, note).Run(note, rules).Outcome);
            Assert.AreEqual(new SessionItemFieldWrites(9, false), session.QueryItemFieldWrites(noteEntity), "a written item takes the start");
            // Another item type does nothing for set written start (the original writes the field for a written item only); a scenery object takes neither.
            var other = Row(2, GenericType, ScrPoint.Use, 852);
            var scenery = Row(3, SceneryType, ScrPoint.Use, 853);
            var version = session.Version;
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, other).Run(other, rules).Outcome);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, scenery).Run(scenery, rules).Outcome);
            Assert.AreEqual(version, session.Version, "nothing written");
            // The display toggle takes an item of the types 5..14, and a second toggle gives the bit back.
            var toggled = Row(4, GenericType, ScrPoint.Use, 853);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, toggled).Run(toggled, rules).Outcome);
            Assert.AreEqual(new SessionItemFieldWrites(null, true), session.QueryItemFieldWrites(AreaUseScriptHost.EntityId(toggled)));
            var twice = Row(5, WrittenType, ScrPoint.Use, 854);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, Host(session, content, null, twice).Run(twice, rules).Outcome);
            Assert.IsTrue(session.QueryItemFieldWrites(AreaUseScriptHost.EntityId(twice)).IsEmpty, "two toggles in one run leave nothing");
            // The fields are saved.
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            Assert.AreEqual(new SessionItemFieldWrites(9, false), loaded.QueryItemFieldWrites(noteEntity));
            Assert.AreEqual(2, loaded.QueryAllItemFieldWrites().Count);
        });
    }

    // ARC-SCRIPT-3597: a made item's examine script toggles its inventory display: the session hands the request up and the shown map's use host checks and applies it, though the item owns no object row.
    [TestMethod]
    public void An_item_runs_handed_up_object_state_is_checked_and_applied_by_the_use_host()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var host = Host(session, content, null);
            session.AttachItemScripts(prototype => prototype == Herb.Prototype ? [new(SessionScriptPoint.Examine, 853, 0, 0)] : null);
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            session.CreateMadeItem(new(entity, Herb, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
            var ran = session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (ran.Disposition, ran.Failure));
            Assert.IsFalse(session.HasItemScriptHandUps, "ARC-SCRIPT-4671: applied as the run ended");
            Assert.AreEqual(new SessionItemFieldWrites(null, true), session.QueryItemFieldWrites(entity));
        });
    }

    // ARC-SCRIPT-3599, ARC-SCRIPT-4671: the use host applies an item run's hand-up as the run ends, so a save right after the move is made and holds its state.
    [TestMethod]
    public void A_save_right_after_an_item_move_holds_the_state_the_run_handed_up()
    {
        WithContent(content =>
        {
            var directory = Directory.CreateTempSubdirectory("arc-script-3599-").FullName;
            try
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var host = Host(session, content, null);
                session.AttachItemScripts(prototype => prototype == Herb.Prototype ? [new(SessionScriptPoint.Examine, 853, 0, 0)] : null);
                var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
                session.CreateMadeItem(new(entity, Herb, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
                var items = new AreaItemScriptHost(session, [], content, shownScripts: () => host);
                Assert.AreEqual(GameSessionDisposition.Changed, session.RunItemExamine(session.Version, entity, items).Disposition);
                Assert.IsFalse(session.HasUnappliedItemRunEffects);
                var cell = AreaGridSession.Cell(AreaGridSession.Spawn);
                var placement = new ActorPlacement(new(1), new(checked((int)cell.X), checked((int)cell.Y)), NeighborDirection.XPlus);
                var slot = GameSessionSaveSlot.QuickSave(directory);
                Assert.IsTrue(AreaQuickSave.Save(session, placement, slot).Saved);
                using var loaded = AreaQuickSave.Load(slot, session, _ => null).Owner!;
                Assert.AreEqual(new SessionItemFieldWrites(null, true), loaded.QueryItemFieldWrites(entity), "the save holds the move's state effect");
            }
            finally { Directory.Delete(directory, recursive: true); }
        });
    }

    // ARC-SCRIPT-4671: a sector toggle needs a use host of the map to apply as the run ends, so over no shown map the run is refused by name.
    [TestMethod]
    public void An_item_runs_sector_toggle_over_no_shown_map_is_refused_by_name()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            session.AttachItemScripts(prototype => prototype == Herb.Prototype ? [new(SessionScriptPoint.Examine, 844, 0, 0)] : null);
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            session.CreateMadeItem(new(entity, Herb, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
            var before = ScrRefusalRecord.Shared.Entries().Where(entry => entry.Reason.Contains("toggle sector blocked needs the shown map", StringComparison.Ordinal)).Sum(entry => entry.Count);
            var ran = session.RunItemExamine(session.Version, entity, new AreaItemScriptHost(session, [], content));
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, ran.Failure);
            Assert.IsFalse(session.HasItemScriptHandUps, "nothing waits for a map that is not shown");
            Assert.AreEqual(before + 1, ScrRefusalRecord.Shared.Entries().Where(entry => entry.Reason.Contains("toggle sector blocked needs the shown map", StringComparison.Ordinal)).Sum(entry => entry.Count));
        });
    }

    // ARC-SCRIPT-4671: with another map shown, a request that would wait for the item's map is refused by name rather than left queued.
    [TestMethod]
    public void An_item_runs_object_state_with_another_map_shown_is_refused_by_name()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            session.AttachItemScripts(prototype => prototype == Herb.Prototype ? [new(SessionScriptPoint.Examine, 853, 0, 0)] : null);
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            session.CreateMadeItem(new(entity, Herb, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
            var other = new AreaUseScriptHost(session, 2, [], [], content, World());
            var ran = session.RunItemExamine(session.Version, entity, new AreaItemScriptHost(session, [], content, shownScripts: () => other));
            // Script 853 toggles the item's own inventory display: handed up, so nothing but its map's use host could apply it.
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, ran.Failure);
            Assert.IsFalse(session.HasItemScriptHandUps);
        });
    }

    // ARC-SCRIPT-3598: the hero's teleport of an item run is checked before the move commits and queued by the shown map's use host after it; a host without the seams, a refusing transfer and a teleport of an object that is no NPC leave the move undone.
    [TestMethod]
    public void An_item_runs_teleport_of_the_hero_is_checked_and_queued_by_the_use_host()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var script = 860;
            session.AttachItemScripts(prototype => prototype == Herb.Prototype ? [new(SessionScriptPoint.Examine, script, 0, 0)] : null);
            var entity = session.NextObjectEntity(SessionObjectOrigin.Made)!;
            session.CreateMadeItem(new(entity, Herb, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
            var queued = new List<ScrTeleport>();
            string? answer = "arrival not admitted";
            var host = Host(session, content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null, HeroTeleportRefusal: _ => answer, RequestHeroTeleport: queued.Add));
            var bare = Host(session, content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));
            var shown = bare;
            var items = new AreaItemScriptHost(session, [], content, shownScripts: () => shown);
            var version = session.Version;
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, session.RunItemExamine(session.Version, entity, items).Failure, "no seams");
            shown = host;
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, session.RunItemExamine(session.Version, entity, items).Failure, "the transfer refuses");
            answer = null;
            script = 861;
            Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, session.RunItemExamine(session.Version, entity, items).Failure, "the item is no NPC of the shown map");
            Assert.AreEqual((version, 0), (session.Version, queued.Count));
            script = 860;
            var ran = session.RunItemExamine(session.Version, entity, items);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (ran.Disposition, ran.Failure));
            // ARC-SCRIPT-4671: queued as the run ended.
            Assert.AreEqual((77, true, false), (queued.Single().RuntimeMap, host.IsPc(queued.Single().Object), session.HasItemScriptHandUps));
        });
    }

    // ARC-SCRIPT-3598: an NPC's teleport goes through the world's NPC seam as a use run's does; the hero's together with another object's is not told apart.
    [TestMethod]
    public void An_item_runs_teleport_of_an_npc_uses_the_npc_seam_and_a_mixed_move_is_refused()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var npc = Row(1, 16, ScrPoint.Use, 853);
            var moved = new List<ScrTeleport>();
            var host = Host(session, content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null, NpcTeleportRefusal: _ => null, RequestNpcTeleport: moved.Add,
                HeroTeleportRefusal: _ => null, RequestHeroTeleport: moved.Add), npc);
            var other = new ScrTeleport(new ScrObjectRef(1, AreaUseScriptHost.EntityId(npc)), 5076, 5, 6, null);
            var hero = other with { Object = host.Pc };
            Assert.IsNull(host.ItemTeleportRefusal([other]));
            StringAssert.Contains(host.ItemTeleportRefusal([hero, other]), "another object");
            StringAssert.Contains(host.ItemSkillUseRefusal([new(other.Object, null, other.Object, 14, 0)]), "AI host");
        });
    }

    // ARC-SCRIPT-3602 (TT20): the host's own item use takes the hero's teleport of the use script: checked before anything applies, queued once the run applied; a refused one leaves the use undone.
    [TestMethod]
    public void An_item_use_scripts_teleport_of_the_hero_is_checked_and_queued_as_the_map_transfer()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var (runtime, _) = AreaMapTransfersTests.Load();
            var transfers = new AreaMapTransfers(runtime, AreaMapTransfersTests.Set(runtime), AreaMapTransfersTests.Destinations(runtime));
            var away = Row(6, GenericType, ScrPoint.Use, 862);
            var skip = Row(7, GenericType, ScrPoint.Use, 863);
            string? answer = "arrival not admitted";
            var queued = new List<ScrTeleport>();
            var host = Host(session, content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null, HeroTeleportRefusal: t => answer ?? transfers.ScriptTeleportRefusal(t),
                RequestHeroTeleport: t => { queued.Add(t); transfers.QueueScriptTeleport(t); }), away, skip);
            var bare = Host(session, content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null), away);
            var entity = AreaUseScriptHost.EntityId(away);

            foreach (var refused in new[] { bare.RunItemUse(1, entity, session.Rules.Scripts), host.RunItemUse(1, entity, session.Rules.Scripts) })
            {
                Assert.AreEqual(AreaScriptedUseOutcome.TeleportRefused, refused.Outcome, refused.Detail);
                Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(refused));
                Assert.IsFalse(AreaUseScriptHost.NpcItemUseGoesOn(refused));
            }
            // ARC-SCRIPT-4372 (IAD4): the flag line before the refused teleport applied at its line; only the teleport itself is refused (nothing queued).
            Assert.AreEqual((true, 0), (host.GlobalFlag(40), queued.Count), "a line before the refused teleport applied at its line");
            Assert.IsNull(transfers.Pending);

            answer = null;
            var ran = host.RunItemUse(1, entity, session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.Teleport, ScrOutcome.RunDefault), (ran.Outcome, ran.Run!.Outcome), ran.Detail);
            Assert.IsTrue(host.GlobalFlag(40));
            Assert.AreEqual((77, 5L, 6L), (queued.Single().RuntimeMap, (long)queued.Single().X, (long)queued.Single().Y));
            Assert.IsNotNull(transfers.Pending);
            Assert.IsTrue(AreaUseScriptHost.ReadingGoesOn(ran));
            Assert.IsTrue(AreaUseScriptHost.NpcItemUseGoesOn(ran));
            // A pending transfer drops the next request (TR4); the run still applies and its answer decides.
            var pending = transfers.Pending;
            var stopped = host.RunItemUse(1, AreaUseScriptHost.EntityId(skip), session.Rules.Scripts);
            Assert.AreEqual((AreaScriptedUseOutcome.Teleport, ScrOutcome.SkipDefault), (stopped.Outcome, stopped.Run!.Outcome), stopped.Detail);
            Assert.AreSame(pending, transfers.Pending);
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(stopped));
            Assert.IsFalse(AreaUseScriptHost.NpcItemUseGoesOn(stopped));
        });
    }

    [TestMethod]
    public void A_containers_toggle_opens_to_the_next_frame_and_closes_to_the_previous_one()
    {
        // 0x502BC0 (next frame) and 0x502C00 (previous frame, never below 0): an open container of three frames goes 2 -> 1 -> 0, a closed one opens to 1.
        var container = new AreaScriptOpenable(default!, default!, null, 3);
        Assert.AreEqual(1, container.ToggledFrame(0));
        Assert.AreEqual(1, container.ToggledFrame(2));
        Assert.AreEqual(0, container.ToggledFrame(1));
        Assert.AreEqual(0, new AreaScriptOpenable(default!, default!, null, 1).ToggledFrame(0), "a one-frame container cannot open");
    }
}
