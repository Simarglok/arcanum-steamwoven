using Arcanum.Data.Characters;
using System.Buffers.Binary;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Locks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-2335 (ledger IV1-IV8): the display-case shape of the temple items' insert-item scripts (a loop for over the containers of the vicinity, a name test on the looped object, change art number on it) under the
// session's item set, with the host's world part answering the vicinity of the item, the names and the art plan. Script numbers, names and art ids are invented.
[TestClass]
public sealed class ItemWorldScriptTests
{
    private const byte Counter = 0, Triggerer = 0, Attachee = 1, LocalVariable = 2, Number = 3, Looped = 10, LocalObject = 11, EveryContainer = 17, AnyContainer = 18, EveryFollower = 2, AnyFollower = 3, EveryScenery = 15, AnyScenery = 16, Everyone = 8, Anyone = 9;
    private const int Every = 810, Any = 811, Twice = 812, EveryFollowerScript = 813, AnyFollowerScript = 814, ToggleSelf = 815, ToggleSelfTwice = 816, ToggleHero = 817, Quest = 820, Typed = 821, Assigned = 822, DeadGated = 823, GeneratorGated = 824, GeneratorSlot = 7, ScenerySweep = 850, ScenerySweepAny = 851, CritterCalls = 852, CritterCallsAny = 853, Callee = 3500, CalleeLine = 4, ScenerySwitch = 854, CaseName = 1205, NewArt = 4, BaselineArt = 100, QuestNumber = 1005, ContainerType = 2,
        SetQuest = 830, CompleteQuest = 831, GiveSmall = 832, GiveBig = 833, GiveTwice = 834, SetThenRead = 835, SetOnItem = 836, SetInvalid = 837, CompleteBig = 838, SetThenGive = 839, GiveThenStat = 840, StatThenGive = 841, GiveThenRatio = 842, RatioThenGive = 843, SetCallRead = 844, GiveThenXp = 845, XpThenGive = 846, SetThenStop = 847, XpEffect = 60,
        ToggleGen = 860, ToggleGenTwice = 861, ToggleGenThenRead = 862, ToggleGenOutside = 863, ToggleGenThenSector = 864, ToggleTwoSlots = 865, ToggleSectorTwice = 866, MakeObject = 867, SchemeThenAward = 868, AwardThenScheme = 869, SpendAndOpen = 872, ToggleSector = 873;
    private const int DistanceToHero = 870, DistanceItemToHero = 871;
    private const int RandomRoll = 900, RandomTwice = 901, RandomThenRefuse = 902, SocialRead = 903, OriginRead = 904, SocialOfHero = 905, GrantFate = 906, GrantFateTwice = 907, GrantFateItem = 908, DeclineAfterDraw = 909, DeclineAfterFate = 910;
    private const byte PlayerKind = 21;
    private const int HandedUp = 920;
    private const int StoryRaise = 880, StoryReadBack = 881, RumorOfHero = 882, RumorOfItem = 883, RumorOutOfRange = 884, RenameSelf = 885, RenameSelfTwice = 886, RenameHero = 887, ChangeLooped = 888, ChangeHero = 889, ChangeThenRead = 890, ChangeUnkept = 891, ChangeLater = 892, CallDialogOfLooped = 893, ChangedTo = 1358, RumorNumber = 1500, RenamedTo = 2805, DataName = 3100;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private sealed record Clause(int Type, (byte Kind, int Value)[] Operands);
    private static Clause C(int type, params (byte, int)[] operands) => new(type, operands);
    private static (Clause, Clause, Clause) Do(Clause action) => (C(0), action, C(0));
    private static (Clause, Clause, Clause) If(Clause condition, Clause action) => (condition, action, C(0));
    private static (byte, int) N(int value) => (Number, value);

    private static ScrProgram Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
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
        return ScrProgram.Read(bytes).Program!;
    }


    // ARC-SCRIPT-2377 (IV44): random (37) of 1..1000 into local variable 0 (and, twice, a second draw into variable 1), then every container in the vicinity gets the last number drawn as its art number (the art is what the test reads back);
    // `thenRefuse` ends the run on a quest write the session refuses (a quest outside the log).
    private static ScrProgram RandomProgram(int draws, bool thenRefuse = false)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        for (var i = 0; i < draws; i++) lines.Add(Do(C(ScrCatalogue.Action.Random, N(1), N(1000), (LocalVariable, i))));
        if (thenRefuse) lines.Add(Do(C(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(5), N(2))));
        lines.Add(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))));
        lines.Add(Do(C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), (LocalVariable, draws - 1))));
        lines.Add(Do(C(ScrCatalogue.Action.LoopEnd)));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // ARC-SCRIPT-2377 (IV45): get social class (38) or get origin (39) of the looped container into a variable, which becomes its art number; `of` reads the object named instead (the hero, outside the loop).
    private static ScrProgram FieldProgram(int action, (byte, int)? of = null)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        if (of is { } who) lines.Add(Do(C(action, who, (LocalVariable, 0))));
        lines.Add(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))));
        if (of is null) lines.Add(Do(C(action, (Looped, 0), (LocalVariable, 0))));
        lines.Add(Do(C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), (LocalVariable, 0))));
        lines.Add(Do(C(ScrCatalogue.Action.LoopEnd)));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // ARC-SCRIPT-2377 (IV46): grant fate point (117) of one object, `times` times.
    private static ScrProgram FateProgram(byte kind, int times = 1)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        for (var i = 0; i < times; i++) lines.Add(Do(C(ScrCatalogue.Action.GrantFatePoint, (kind, 0))));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // ARC-SCRIPT-2376 (IV25): the dialog loops of the installed scripts: the looped critter that carries the name is sent a deferred call into a dialog script (call script in: script, line, the hero as triggerer, the looped one as attachee, 2 seconds).
    private static ScrProgram CallLoop(byte listKind) => Program(Do(C(ScrCatalogue.Action.LoopFor, (listKind, 0))),
        If(C(ScrCatalogue.Condition.IsNamed, (Looped, 0), N(CaseName)), C(ScrCatalogue.Action.CallScriptIn, N(Callee), N(CalleeLine), (Triggerer, 0), (Looped, 0), N(2))),
        Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram Loop(byte listKind, byte testKind, int times = 1)
    {
        var lines = new List<(Clause, Clause, Clause)> { Do(C(ScrCatalogue.Action.LoopFor, (listKind, 0))) };
        for (var i = 0; i < times; i++) lines.Add(If(C(ScrCatalogue.Condition.IsNamed, (testKind, 0), N(CaseName)), C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))));
        lines.Add(Do(C(ScrCatalogue.Action.LoopEnd)));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // ARC-SCRIPT-3598: use item with skill of an item run is checked by the world host and handed up; a refusal leaves the move undone.
    [TestMethod]
    public void A_use_item_with_skill_of_an_item_run_is_checked_and_handed_up()
    {
        var program = Program(Do(C(ScrCatalogue.Action.UseItemWithSkill, (Triggerer, 0), (Attachee, 0), (Triggerer, 0), N(14), N(5))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        using var owner = Owner();
        var host = new Host(HandedUp) { SkillUseAnswer = null };
        host.Programs[HandedUp] = program;
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual((14, 5), host.SkillUsesAsked.Single().Select(use => (use.Skill, use.Modifier)).Single());
        Assert.AreEqual(5, owner.TakeItemScriptHandUps().Single().Effects.SkillUses.Single().Modifier);

        using var refusing = Owner();
        var before = refusing.Version;
        var no = new Host(HandedUp);
        no.Programs[HandedUp] = program;
        var refused = refusing.PickUpItem(before, "oid:tome", Accept, no);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, refusing.Version));
        Assert.IsFalse(refusing.HasItemScriptHandUps);
    }

    // ARC-SCRIPT-3598: the teleports of an item run, 44 and 102, of the hero or another object, likewise; a later run of the move is not held back (the original moves the object at the next ping too) and its check counts the earlier ones.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_teleport_of_an_item_run_is_checked_and_handed_up(bool fade)
    {
        var action = fade ? C(ScrCatalogue.Action.FadeAndTeleport, N(2), N(0), N(0), (Triggerer, 0), N(5076), N(5), N(6)) : C(ScrCatalogue.Action.Teleport, (Triggerer, 0), N(5076), N(5), N(6));
        var program = Program(Do(action), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var host = new Host(HandedUp) { GetScript = HandedUp, TeleportAnswer = null };
        host.Programs[HandedUp] = program;
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        CollectionAssert.AreEqual(new[] { 1, 2 }, host.TeleportsAsked.Select(asked => asked.Length).ToArray(), "the second ask counts the first run's teleport");
        var handed = owner.TakeItemScriptHandUps().SelectMany(handUp => handUp.Effects.Teleports).ToArray();
        Assert.AreEqual((2, 77, 5L, 6L, fade), (handed.Length, handed[0].RuntimeMap, (long)handed[0].X, (long)handed[0].Y, handed[0].Fade is not null));

        using var refusing = Owner();
        var before = refusing.Version;
        var no = new Host(HandedUp);
        no.Programs[HandedUp] = program;
        var refused = refusing.PickUpItem(before, "oid:tome", Accept, no);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, refusing.Version));
        Assert.IsFalse(refusing.HasItemScriptHandUps);
    }

    // ARC-SCRIPT-2347 (IV13): the same display case, gated on the hero's quest state, on the looped object's type read into a variable and on the looped object kept in an object variable.
    private static ScrProgram QuestGated(int state) => Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        If(C(ScrCatalogue.Condition.PcQuestState, (Triggerer, 0), N(QuestNumber), N(state)), C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))),
        Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram TypeGated(int type) => Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        Do(C(ScrCatalogue.Action.GetObjectType, (Looped, 0), (LocalVariable, 0))),
        If(C(ScrCatalogue.Condition.Equal, (LocalVariable, 0), N(type)), C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))),
        Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram AssignGated() => Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        Do(C(ScrCatalogue.Action.AssignObject, (LocalObject, 0), (Looped, 0))),
        If(C(ScrCatalogue.Condition.IsNamed, (LocalObject, 0), N(CaseName)), C(ScrCatalogue.Action.ChangeArtNumber, (LocalObject, 0), N(NewArt))),
        Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram Gated(Clause condition) => Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        If(condition, C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))), Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2374 (IV18–IV21): set PC quest state (16) of the triggerer and give quest experience (63), in the shapes the installed scripts use.
    private static ScrProgram SetQuestOf(byte kind, int quest, int state) => Program(Do(C(ScrCatalogue.Action.SetPcQuestState, (kind, 0), N(quest), N(state))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram Give(int level, int times = 1)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        for (var i = 0; i < times; i++) lines.Add(Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(level))));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // The write, then the same quest read back in the same run: the later read sees the earlier write (the original applies as it goes).
    private static ScrProgram SetAndRead(int quest, int state) => Program(Do(C(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(quest), N(state))),
        Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        If(C(ScrCatalogue.Condition.PcQuestState, (Triggerer, 0), N(quest), N(state)), C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))),
        Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2410 (IV19): the write is a call-ex callee's (line 5 of the same script), the read is the caller's after it: the callee's write is applied as the run goes.
    private static ScrProgram SetCallAndRead(int quest, int state) => Program(Do(C(ScrCatalogue.Action.CallScriptEx, (Attachee, 0), N(SessionScriptPoint.InsertItem), N(5), (Triggerer, 0))),
        Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        If(C(ScrCatalogue.Condition.PcQuestState, (Triggerer, 0), N(quest), N(state)), C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))),
        Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)),
        Do(C(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(quest), N(state))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2410 (IV20): an award and an experience gain effect of the hero's list in one run, in either order (the award reads the list as the actions before it left it).
    private static ScrProgram GiveThenAddXp() => Program(Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(1))),
        Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(XpEffect), N(5))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2410: a quest write, then a call-ex of a point outside the script points: the dispatcher ends the run with its effects dropped.
    private static ScrProgram SetThenCallOutsidePoints() => Program(Do(C(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(1004), N(4))),
        Do(C(ScrCatalogue.Action.CallScriptEx, (Attachee, 0), N(99), N(0), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram AddXpThenGive() => Program(Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(XpEffect), N(5))),
        Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(1))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram SetAndGive(int quest, int state, int level) => Program(Do(C(ScrCatalogue.Action.SetPcQuestState, (Triggerer, 0), N(quest), N(state))),
        Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(level))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2394: the hero's level (get stat 17) read after / before a quest experience award of the same run.
    private static ScrProgram GiveAndStat(int level, bool statFirst)
    {
        var give = Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(level)));
        var read = Do(C(ScrCatalogue.Action.GetStat, (Number, GameSessionOwner.ScriptStatLevel), (Triggerer, 0), (Counter, 0)));
        return statFirst ? Program(read, give, Do(C(ScrCatalogue.Action.ReturnRunDefault))) : Program(give, read, Do(C(ScrCatalogue.Action.ReturnRunDefault)));
    }

    // ARC-SCRIPT-2394: the power ratio (aptitude) read after / before the award: an auto-level scheme may buy the magick and tech points the aptitude derives from.
    private static ScrProgram GiveAndRatio(int level, bool ratioFirst)
    {
        var give = Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(level)));
        var read = Do(C(ScrCatalogue.Action.MagickTechAdjustment, N(10), (Attachee, 0), (Triggerer, 0), (Counter, 0)));
        return ratioFirst ? Program(read, give, Do(C(ScrCatalogue.Action.ReturnRunDefault))) : Program(give, read, Do(C(ScrCatalogue.Action.ReturnRunDefault)));
    }

    // ARC-SCRIPT-2378 (IV32–IV35): toggle monster generator (110) of the given slots in order, then optionally the condition 46 of `slot` read on the looped containers (the later read sees the toggle).
    private static ScrProgram ToggleSectors(int times) => Program([.. Enumerable.Repeat(Do(C(ScrCatalogue.Action.ToggleSectorBlocked, N(1), N(1))), times), Do(C(ScrCatalogue.Action.ReturnRunDefault))]);

    private static ScrProgram ToggleGenerators(int[] slots, bool read = false)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        foreach (var slot in slots) lines.Add(Do(C(ScrCatalogue.Action.ToggleMonsterGenerator, N(slot))));
        if (read)
        {
            lines.Add(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))));
            lines.Add(If(C(ScrCatalogue.Condition.MonsterGenDisabled, N(GeneratorSlot)), C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), N(NewArt))));
            lines.Add(Do(C(ScrCatalogue.Action.LoopEnd)));
        }
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // ARC-SCRIPT-2346: toggle state (56) of one object, `times` times.
    private static ScrProgram Toggle(byte kind, int times = 1)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        for (var i = 0; i < times; i++) lines.Add(Do(C(ScrCatalogue.Action.ToggleState, (kind, 0))));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    // ARC-SCRIPT-2426 (IV36-IV39): distance between (71) of two objects into a local variable, then the art of every container in the vicinity changed to that number (the art number is what the test reads back).
    private static ScrProgram Distance(byte from, byte to) => Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        Do(C(ScrCatalogue.Action.DistanceBetween, (from, 0), (to, 0), (LocalVariable, 0))),
        Do(C(ScrCatalogue.Action.ChangeArtNumber, (Looped, 0), (LocalVariable, 0))), Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2375 (IV28-IV30): the story-state, set rumor and rename shapes of the installed point 21 scripts (1094, 1103, 1566, 1573), with invented numbers.
    private static ScrProgram StoryRaiseProgram() => Program(Do(C(ScrCatalogue.Action.GetStoryState, (LocalVariable, 0))), Do(C(ScrCatalogue.Action.SetStoryState, N(19))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // A raise the same run reads back, then a rumor gated on what it read (5).
    private static ScrProgram StoryReadBackProgram() => Program(Do(C(ScrCatalogue.Action.SetStoryState, N(5))), Do(C(ScrCatalogue.Action.GetStoryState, (LocalVariable, 0))),
        If(C(ScrCatalogue.Condition.Equal, (LocalVariable, 0), N(5)), C(ScrCatalogue.Action.SetRumor, N(RumorNumber), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram RumorProgram(byte who, int rumor = RumorNumber) => Program(Do(C(ScrCatalogue.Action.SetRumor, N(rumor), (who, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    // ARC-SCRIPT-2432 (IV40): the shape of script 2103's last command: everyone around, change script of the looped object's dialog point (9) to a number; twice: a second change of the same point in the same run.
    private static ScrProgram ChangeScriptProgram((byte, int) who, bool twice = false, int to = ChangedTo)
    {
        var lines = new List<(Clause, Clause, Clause)> { Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))), Do(C(ScrCatalogue.Action.ChangeScript, who, N(ScrPoint.Dialog), N(to))) };
        if (twice) lines.Add(Do(C(ScrCatalogue.Action.ChangeScript, who, N(ScrPoint.Dialog), N(to + 1))));
        lines.Add(Do(C(ScrCatalogue.Action.LoopEnd)));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program(lines.ToArray());
    }

    // ARC-SCRIPT-2469 (IV40): a run that reads the looped object's dialog point the way call-ex does (the held slot's script runs): the read side of a change made by an earlier run of the same move.
    private static ScrProgram CallDialogProgram() => Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryContainer, 0))),
        Do(C(ScrCatalogue.Action.CallScriptEx, (Looped, 0), N(ScrPoint.Dialog), N(0), (Triggerer, 0))), Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static ScrProgram RenameProgram(byte who, int times = 1)
    {
        var lines = new List<(Clause, Clause, Clause)>();
        for (var i = 0; i < times; i++) lines.Add(Do(C(ScrCatalogue.Action.Rename, (who, 0), N(RenamedTo + i))));
        lines.Add(Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        return Program([.. lines]);
    }

    private sealed class Host(int script) : ISessionItemScriptHost, ISessionItemWorldHost
    {
        // ARC-SCRIPT-3597: the answer of the object-state check (the default refuses, as a host that cannot apply them) and the requests of each ask.
        public string? ObjectStateAnswer { get; init; } = "no world";
        public List<ScrObjectStateRequest[]> StatesAsked { get; } = [];
        public string? ObjectStateRefusal(IReadOnlyList<ScrObjectStateRequest> states) { StatesAsked.Add([.. states]); return ObjectStateAnswer; }
        public bool? IsOpen(ScrObjectRef obj) => false;
        public bool? CanOpen(ScrObjectRef obj) => true;
        // ARC-SCRIPT-3598: the answers of the use item with skill and teleport checks (the default refuses) and the requests of each ask.
        public string? SkillUseAnswer { get; init; } = "no world";
        public List<ScrSkillUse[]> SkillUsesAsked { get; } = [];
        public string? SkillUseRefusal(IReadOnlyList<ScrSkillUse> uses) { SkillUsesAsked.Add([.. uses]); return SkillUseAnswer; }
        public string? TeleportAnswer { get; init; } = "no world";
        public List<ScrTeleport[]> TeleportsAsked { get; } = [];
        public string? TeleportRefusal(IReadOnlyList<ScrTeleport> teleports) { TeleportsAsked.Add([.. teleports]); return TeleportAnswer; }
        public string? CreationAnswer { get; init; } = "no world";
        public int CreationsAsked { get; private set; }
        public string? CreationRefusal(IReadOnlyList<ScrCreateRequest> creations) { CreationsAsked = creations.Count; return CreationAnswer; }
        public Dictionary<int, ScrProgram> Programs { get; } = new() { [Every] = Loop(EveryContainer, Looped), [Any] = Loop(EveryContainer, AnyContainer), [Twice] = Loop(EveryContainer, Looped, 2),
            [Quest] = QuestGated(2), [Typed] = TypeGated(ContainerType), [Assigned] = AssignGated(),
            [DeadGated] = Gated(C(ScrCatalogue.Condition.IsDead, (Looped, 0))), [GeneratorGated] = Gated(C(ScrCatalogue.Condition.MonsterGenDisabled, N(GeneratorSlot))),
            [ScenerySweep] = Loop(EveryScenery, Looped), [ScenerySwitch] = Program(Do(C(ScrCatalogue.Action.LoopFor, (EveryScenery, 0))), Do(C(ScrCatalogue.Action.ToggleState, (Looped, 0))), Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault))), [ScenerySweepAny] = Loop(EveryScenery, AnyScenery), [CritterCalls] = CallLoop(Everyone), [CritterCallsAny] = CallLoop(Anyone),
            [EveryFollowerScript] = Loop(EveryFollower, Looped), [AnyFollowerScript] = Loop(EveryFollower, AnyFollower),
            [SetQuest] = SetQuestOf(Triggerer, 1004, 2), [CompleteQuest] = SetQuestOf(Triggerer, 1004, 4), [GiveSmall] = Give(1), [GiveBig] = Give(5), [GiveTwice] = Give(1, 2),
            [SetThenRead] = SetAndRead(1004, 2), [SetOnItem] = SetQuestOf(Attachee, 1004, 4), [SetInvalid] = SetQuestOf(Triggerer, 5, 2), [CompleteBig] = SetQuestOf(Triggerer, 1003, 4), [SetThenGive] = SetAndGive(1004, 4, 1), [GiveThenStat] = GiveAndStat(5, false), [StatThenGive] = GiveAndStat(5, true), [GiveThenRatio] = GiveAndRatio(5, false), [RatioThenGive] = GiveAndRatio(5, true), [SetCallRead] = SetCallAndRead(1004, 2), [GiveThenXp] = GiveThenAddXp(), [XpThenGive] = AddXpThenGive(), [SetThenStop] = SetThenCallOutsidePoints(),
            [ToggleGen] = ToggleGenerators([GeneratorSlot]), [ToggleGenTwice] = ToggleGenerators([GeneratorSlot, GeneratorSlot]), [ToggleGenThenRead] = ToggleGenerators([GeneratorSlot], read: true),
            [ToggleGenOutside] = ToggleGenerators([300, -1]), [ToggleSector] = ToggleSectors(1), [ToggleSectorTwice] = ToggleSectors(2),
            [MakeObject] = Program(Do(C(ScrCatalogue.Action.CreateObject, N(5000), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            [SpendAndOpen] = Program(Do(C(ScrCatalogue.Action.UseAmmoUnits, N(2), (Triggerer, 0))), Do(C(ScrCatalogue.Action.StartSchematicUi, (Triggerer, 0))), Do(C(ScrCatalogue.Action.SetAutoLevelScheme, (Triggerer, 0), N(3))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            [SchemeThenAward] = Program(Do(C(ScrCatalogue.Action.SetAutoLevelScheme, (Triggerer, 0), N(3))), Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(5))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            [AwardThenScheme] = Program(Do(C(ScrCatalogue.Action.GiveQuestExperience, (Triggerer, 0), N(5))), Do(C(ScrCatalogue.Action.SetAutoLevelScheme, (Triggerer, 0), N(3))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            [ToggleTwoSlots] = ToggleGenerators([GeneratorSlot, GeneratorSlot + 1, GeneratorSlot]),
            [RandomRoll] = RandomProgram(1), [RandomTwice] = RandomProgram(2), [RandomThenRefuse] = RandomProgram(1, thenRefuse: true), [SocialRead] = FieldProgram(ScrCatalogue.Action.GetSocialClass), [OriginRead] = FieldProgram(ScrCatalogue.Action.GetOrigin),
            [SocialOfHero] = FieldProgram(ScrCatalogue.Action.GetSocialClass, (Triggerer, 0)), [GrantFate] = FateProgram(Triggerer), [GrantFateTwice] = FateProgram(Triggerer, 2), [GrantFateItem] = FateProgram(Attachee),
            [DeclineAfterDraw] = Program(Do(C(ScrCatalogue.Action.Random, N(1), N(1000), (LocalVariable, 0))), Do(C(ScrCatalogue.Action.ReturnSkipDefault))),
            [DeclineAfterFate] = Program(Do(C(ScrCatalogue.Action.GrantFatePoint, (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnSkipDefault))),
            [DistanceToHero] = Distance(Looped, PlayerKind), [DistanceItemToHero] = Distance(Attachee, Triggerer),
            [ToggleSelf] = Toggle(Attachee), [ToggleSelfTwice] = Toggle(Attachee, 2), [ToggleHero] = Toggle(Triggerer),
            [StoryRaise] = StoryRaiseProgram(), [StoryReadBack] = StoryReadBackProgram(), [RumorOfHero] = RumorProgram(Triggerer), [RumorOfItem] = RumorProgram(Attachee), [RumorOutOfRange] = RumorProgram(Triggerer, 3000),
            [RenameSelf] = RenameProgram(Attachee), [RenameSelfTwice] = RenameProgram(Attachee, 2), [RenameHero] = RenameProgram(Triggerer),
            [ChangeLooped] = ChangeScriptProgram((Looped, 0)), [ChangeHero] = ChangeScriptProgram((Triggerer, 0)), [ChangeThenRead] = ChangeScriptProgram((Looped, 0), twice: true), [ChangeUnkept] = ChangeScriptProgram((Looped, 0)),
            [ChangeLater] = ChangeScriptProgram((Looped, 0), to: ChangedTo + 1), [CallDialogOfLooped] = CallDialogProgram(), [ChangedTo] = SetQuestOf(Triggerer, 1004, 2) }; // ChangedTo is also a script: the one a critter's dialog point runs after the change (ARC-SCRIPT-2469)
        public Dictionary<string, int> Names { get; set; } = new() { ["case"] = CaseName, ["other"] = 3000 };
        public string[]? Vicinity { get; set; } = ["case", "other"];
        public bool? DeadCase { get; set; } = true;
        public int? QuestStateOfHero { get; set; } = 2;
        public int? TypeOfContainers { get; set; } = ContainerType;
        public List<(ScrObjectRef Object, int Quest)> QuestReads { get; } = [];
        public bool Plans { get; set; } = true;
        public bool PlanBaseline { get; set; }
        public bool? DataOff { get; set; } = false;
        public int? NameInData { get; set; } = DataName;
        public SessionOpenableBaseline? Openable { get; set; }
        public List<ScrObjectRef> Centres { get; } = [];
        public string[]? Followers { get; set; } = ["case", "other"];
        public string[]? Scenery { get; set; } = ["case", "other"];
        public string[]? Critters { get; set; } = ["case", "other"];
        public List<ScrObjectRef> SceneryCentres { get; } = [];
        public List<ScrObjectRef> CritterCentres { get; } = [];
        public List<ScrObjectRef> Leaders { get; } = [];
        // ARC-SCRIPT-2426: the location field each object reads (an object that is absent has no place); the objects the run asked for, in order.
        public Dictionary<string, (long X, long Y)> Places { get; } = new() { ["case"] = (100, 50), ["other"] = (130, 20), [SessionEventKinds.PlayerEntity] = (110, 80), ["oid:tome"] = (300, 200) };
        public List<ScrObjectRef> PlaceReads { get; } = [];

        // ARC-SCRIPT-3893: the world service, when a test gives one: the move's runs then admit the whole interpreter set.
        public IScrWorldService? Service { get; init; }
        public IScrWorldService? WorldService(int map) => Service;

        // ARC-SCRIPT-2469: the get script (4) of the tome when a test gives it one: the first run of a pickup, ahead of the insert-item run.
        public int? GetScript { get; init; }

        public ScrSlot? Slot(ScrObjectRef attachee, int point) => attachee.Code == "oid:tome" && point == SessionScriptPoint.InsertItem ? new ScrSlot(script, 0, 0)
            : attachee.Code == "oid:tome" && point == SessionScriptPoint.Get && GetScript is { } get ? new ScrSlot(get, 0, 0)
            : point == ScrPoint.Dialog && KeptCritters.TryGetValue(attachee.Code, out var kept) ? kept : null;
        public ScrScriptLookup Script(int number) => Programs.TryGetValue(number, out var program) ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => throw new InvalidOperationException("the session reads flags itself");
        public int StoryState() => throw new InvalidOperationException("not admitted");
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, $"line {line}", "test");
        public SessionEffectDefinition? EffectDefinition(int number) => number == XpEffect ? XpGainEffect : number == ResistEffect ? ResistanceEffect : null;

        public IReadOnlyList<ScrObjectRef>? ContainersInVicinity(ScrObjectRef item)
        {
            Centres.Add(item);
            return Vicinity?.Select(code => new ScrObjectRef(item.Map, code)).ToArray();
        }

        public IReadOnlyList<ScrObjectRef>? SceneryInVicinity(ScrObjectRef item)
        {
            SceneryCentres.Add(item);
            return Scenery?.Select(code => new ScrObjectRef(item.Map, code)).ToArray();
        }

        public IReadOnlyList<ScrObjectRef>? CrittersInVicinity(ScrObjectRef item)
        {
            CritterCentres.Add(item);
            return Critters?.Select(code => new ScrObjectRef(item.Map, code)).ToArray();
        }

        public IReadOnlyList<ScrObjectRef>? FollowersOf(ScrObjectRef leader)
        {
            Leaders.Add(leader);
            return Followers?.Select(code => new ScrObjectRef(leader.Map, code)).ToArray();
        }

        public int? NameOf(ScrObjectRef obj) => Names.TryGetValue(obj.Code, out var name) ? name : null;
        public bool? IsMindControlled(ScrObjectRef obj) => Names.ContainsKey(obj.Code) ? false : null;

        public int? QuestState(ScrObjectRef obj, int quest)
        {
            QuestReads.Add((obj, quest));
            return QuestStateOfHero;
        }

        // "case" is the dead one (the host decides what its objects are), "other" is alive.
        public bool? IsDead(ScrObjectRef obj) => obj.Code == "case" ? DeadCase : obj.Code == "other" ? false : null;

        // The other container ("other") has a different type, which the typed script must leave alone.
        public int? ObjectType(ScrObjectRef obj) => obj.Code == "case" ? TypeOfContainers : obj.Code == "other" ? ContainerType + 1 : null;

        public (long X, long Y)? LocationOf(ScrObjectRef obj)
        {
            PlaceReads.Add(obj);
            return Places.TryGetValue(obj.Code, out var at) ? at : null;
        }

        // ARC-SCRIPT-2432 (IV40): the critters whose dialog slot the host keeps (the held slot each answers), and the slot writes it was asked to plan.
        public Dictionary<string, ScrSlot> KeptCritters { get; } = new() { ["case"] = new(1000, 5, 6) };
        public List<ScrWriteback> PlannedSlots { get; } = [];

        public IReadOnlyList<MapChangeEdit>? PlanObjectSlot(ScrWriteback write)
        {
            PlannedSlots.Add(write);
            if (write.Attachee is not { } obj || !KeptCritters.ContainsKey(obj.Code) || write.Point != ScrPoint.Dialog) return null;
            return [new(new SessionMapId(obj.Map), DialogKey(obj.Code, "script"), write.Slot.Script), new(new SessionMapId(obj.Map), DialogKey(obj.Code, "lf"), write.Slot.LocalFlags),
                new(new SessionMapId(obj.Map), DialogKey(obj.Code, "ctr"), write.Slot.Counters)];
        }

        // ARC-SCRIPT-2377 (IV45): the social class and the origin each object reads (the hero reads 0, as the use host answers; an object that is absent has no row).
        public Dictionary<string, int> SocialClasses { get; } = new() { ["case"] = 7, ["other"] = 9, [SessionEventKinds.PlayerEntity] = 0 };
        public Dictionary<string, int> Origins { get; } = new() { ["case"] = 3, ["other"] = 4, [SessionEventKinds.PlayerEntity] = 0 };
        public int? SocialClassOf(ScrObjectRef obj) => SocialClasses.TryGetValue(obj.Code, out var value) ? value : null;
        public int? OriginOf(ScrObjectRef obj) => Origins.TryGetValue(obj.Code, out var value) ? value : null;

        public bool? ItemOffInData(ScrObjectRef item) => DataOff;
        public int? ItemNameInData(ScrObjectRef item) => NameInData;

        public SessionObjectArtPlan? ArtPlan(ScrObjectRef obj, int number) => !Plans ? null
            : new(new SessionMapId(obj.Map), obj.Code, PlanBaseline ? BaselineArt : (uint)number, BaselineArt, Openable is null ? null : new SessionOpenable(new SessionMapId(obj.Map), obj.Code), Openable);
    }

    // withExperience: the session holds experience tables (ExperienceStateTests.Rules: level 2 at 1010 points, quest experience level 1 gives 700 and level 5 1300, quest 1003 is level 5, every other quest level 1).
    private static GameSessionOwner Owner(bool withExperience = false, SessionExperienceRules? rules = null, int experience = 0, params int[] scriptPoints)
    {
        var created = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf([8, 8, 8, 8, 14, 8, 8, 8, 0, 0]) with { Experience = experience }, Experience = rules ?? (withExperience ? ExperienceStateTests.Rules() : null) });
        Assert.AreEqual(GameSessionFailure.None, created.Failure);
        var owner = created.Owner!;
        var seed = InventoryStateTests.Seed();
        var tome = new SessionSeedItem("oid:tome", InventoryStateTests.Facts(SessionItemType.Generic, 5700, 0, 0, null, scriptPoints.Length == 0 ? [SessionScriptPoint.InsertItem] : scriptPoints), new Arcanum.Simulation.Movement.CellCoord(300, 200));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(Exterior, seed with { Items = [.. seed.Items, tome] }).Disposition);
        return owner;
    }

    private static uint? Art(GameSessionOwner owner, string entity) => owner.QueryObjectArt(Exterior, entity);

    [TestMethod]
    public void The_pickup_changes_the_art_of_the_named_container_around_the_item_and_leaves_the_others()
    {
        using var owner = Owner();
        var host = new Host(Every);
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(new ScrObjectRef(Exterior.RuntimeMap, "oid:tome"), host.Centres.Single(), "the vicinity is asked of the item, the attachee");
        Assert.AreEqual(NewArt, (int?)Art(owner, "case"));
        Assert.IsNull(Art(owner, "other"), "a container with another name keeps its art");
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(NewArt, (int?)Art(restored, "case"), "the written art survives a save");
    }

    [TestMethod]
    public void An_any_container_condition_is_true_when_one_container_in_the_vicinity_passes()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(Any)).Disposition);
        // The list condition (kind 18, "any") is true because "case" is named, so every looped container changes, "other" too.
        Assert.AreEqual((NewArt, NewArt), ((int?)Art(owner, "case"), (int?)Art(owner, "other")));
    }

    // ARC-SCRIPT-2376 (IV25, PG3): the scenery kinds 15 and 16 list the scenery around the item, asked of the host's world part.
    [TestMethod]
    public void Every_scenery_loop_changes_the_art_of_the_named_scenery_around_the_item()
    {
        using var owner = Owner();
        var host = new Host(ScenerySweep);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition);
        Assert.AreEqual(new ScrObjectRef(Exterior.RuntimeMap, "oid:tome"), host.SceneryCentres.Single(), "the scenery is asked of the item, the attachee");
        Assert.AreEqual(NewArt, (int?)Art(owner, "case"));
        Assert.IsNull(Art(owner, "other"), "scenery with another name keeps its art");
        Assert.AreEqual(0, host.CritterCentres.Count + host.Centres.Count);
    }

    [TestMethod]
    public void An_any_scenery_condition_is_true_when_one_scenery_in_the_vicinity_passes()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ScenerySweepAny)).Disposition);
        Assert.AreEqual((NewArt, NewArt), ((int?)Art(owner, "case"), (int?)Art(owner, "other")));
    }

    // ARC-SCRIPT-2376 (IV25, TG4): everyone and anyone in the vicinity list the PCs and NPCs around the item; the looped critter that passes the name test gets a deferred call into a dialog script (call script in), kept in the event queue.
    [TestMethod]
    public void The_critter_loop_schedules_a_dialog_call_for_the_named_critter_around_the_item()
    {
        foreach (var script in new[] { CritterCalls, CritterCallsAny })
        {
            using var owner = Owner();
            var host = new Host(script);
            var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, host);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
            Assert.AreEqual(new ScrObjectRef(Exterior.RuntimeMap, "oid:tome"), host.CritterCentres.Single(), "the critters are asked of the item, the attachee");
            var call = owner.QueryScriptCalls().Single();
            Assert.AreEqual(new SessionScriptCall(Callee, CalleeLine, new(Exterior, SessionEventKinds.PlayerEntity), new(Exterior, "case")), call.Call, "only the named critter is called, with the hero as triggerer and itself as attachee");
            using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
            Assert.AreEqual(call, restored.QueryScriptCalls().Single(), "the call survives a save");
        }
    }

    // ARC-SCRIPT-3597 (IV55): every other object-state action of an item run is handed up for the host, by family: items and lock objects, critters, spells.
    [TestMethod]
    [DataRow(ScrCatalogue.Action.TransferItem, "n,a,t", ScrObjectStateChange.TransferItem)]
    [DataRow(ScrCatalogue.Action.CreateItem, "n,t", ScrObjectStateChange.CreateItem)]
    [DataRow(ScrCatalogue.Action.SetWrittenStart, "a,n", ScrObjectStateChange.SetWrittenStart)]
    [DataRow(ScrCatalogue.Action.DestroyItemNamed, "n,t", ScrObjectStateChange.DestroyItemNamed)]
    [DataRow(ScrCatalogue.Action.ToggleItemInventoryDisplay, "a", ScrObjectStateChange.ToggleItemInventoryDisplay)]
    [DataRow(ScrCatalogue.Action.SetLockState, "a,n", ScrObjectStateChange.SetLockState)]
    [DataRow(ScrCatalogue.Action.ToggleOpenClosed, "a", ScrObjectStateChange.ToggleOpenClosed)]
    [DataRow(ScrCatalogue.Action.Destroy, "t", ScrObjectStateChange.Destroy)]
    [DataRow(ScrCatalogue.Action.Kill, "t", ScrObjectStateChange.Kill)]
    [DataRow(ScrCatalogue.Action.StopAttacking, "t", ScrObjectStateChange.StopAttacking)]
    [DataRow(ScrCatalogue.Action.ToggleInvulnerability, "t", ScrObjectStateChange.ToggleInvulnerability)]
    [DataRow(ScrCatalogue.Action.SetFaction, "t,n", ScrObjectStateChange.SetFaction)]
    [DataRow(ScrCatalogue.Action.CritterDisband, "t", ScrObjectStateChange.Disband)]
    [DataRow(ScrCatalogue.Action.MakeFollow, "a,t", ScrObjectStateChange.MakeFollow)]
    [DataRow(ScrCatalogue.Action.Attack, "t,a", ScrObjectStateChange.Attack)]
    [DataRow(ScrCatalogue.Action.SetReaction, "a,t,n", ScrObjectStateChange.SetReaction)]
    [DataRow(ScrCatalogue.Action.AdjustReaction, "a,t,n", ScrObjectStateChange.AdjustReaction)]
    [DataRow(ScrCatalogue.Action.SetDayStandpoint, "t,n,n", ScrObjectStateChange.SetDayStandpoint)]
    [DataRow(ScrCatalogue.Action.SetNightStandpoint, "t,n,n", ScrObjectStateChange.SetNightStandpoint)]
    [DataRow(ScrCatalogue.Action.SetDayStandpointEx, "t,n,n,n", ScrObjectStateChange.SetDayStandpoint)]
    [DataRow(ScrCatalogue.Action.SetNightStandpointEx, "t,n,n,n", ScrObjectStateChange.SetNightStandpoint)]
    [DataRow(ScrCatalogue.Action.WalkTo, "t,n,n", ScrObjectStateChange.WalkTo)]
    [DataRow(ScrCatalogue.Action.RunTo, "t,n,n", ScrObjectStateChange.RunTo)]
    [DataRow(ScrCatalogue.Action.PerformAnimation, "t,n", ScrObjectStateChange.PerformAnimation)]
    [DataRow(ScrCatalogue.Action.BecomeProne, "t", ScrObjectStateChange.BecomeProne)]
    [DataRow(ScrCatalogue.Action.StealCoins, "t,a", ScrObjectStateChange.StealCoins)]
    [DataRow(ScrCatalogue.Action.Damage, "t,n,n", ScrObjectStateChange.Damage)]
    [DataRow(ScrCatalogue.Action.DamageUnresistable, "t,n,n", ScrObjectStateChange.DamageUnresistable)]
    [DataRow(ScrCatalogue.Action.HealHitPoints, "t,n", ScrObjectStateChange.HealHitPoints)]
    [DataRow(ScrCatalogue.Action.HealFatigue, "t,n", ScrObjectStateChange.HealFatigue)]
    [DataRow(ScrCatalogue.Action.HealPoison, "t,n", ScrObjectStateChange.HealPoison)]
    [DataRow(ScrCatalogue.Action.GiveSpellMastery, "t,n", ScrObjectStateChange.GiveSpellMastery)]
    [DataRow(ScrCatalogue.Action.CastSpell, "t,n,a", ScrObjectStateChange.CastSpell)]
    [DataRow(ScrCatalogue.Action.CastFreeSpell, "t,n,a", ScrObjectStateChange.CastSpell)]
    [DataRow(ScrCatalogue.Action.CastUnresistableSpellBy, "t,n,a", ScrObjectStateChange.CastSpell)]
    [DataRow(ScrCatalogue.Action.CastFreeUnresistableSpell, "t,n,a", ScrObjectStateChange.CastSpell)]
    [DataRow(ScrCatalogue.Action.CastSpellOn, "n,t", ScrObjectStateChange.CastSpell)]
    [DataRow(ScrCatalogue.Action.CastUnresistableSpellOn, "n,t", ScrObjectStateChange.CastSpell)]
    [DataRow(ScrCatalogue.Action.StopSpellOnObject, "n,t", ScrObjectStateChange.StopSpell)]
    public void An_object_state_action_of_an_item_run_is_handed_up_for_the_host(int action, string operands, ScrObjectStateChange change)
    {
        using var owner = Owner();
        var host = new Host(HandedUp) { ObjectStateAnswer = null };
        host.Names["oid:tome"] = DataName;
        host.Programs[HandedUp] = Program(Do(C(action, [.. operands.Split(',').Select(kind => kind switch { "a" => (Attachee, 0), "t" => (Triggerer, 0), _ => N(1) })])), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(change, host.StatesAsked.Single().Single().Change, "the host checked the request before the move committed");
        var handUp = owner.TakeItemScriptHandUps().Single();
        Assert.AreEqual(change, handUp.ObjectStates.Single().Change);
    }

    [TestMethod]
    [DataRow(ScrCatalogue.Action.DestroyItemNamed)]
    [DataRow(ScrCatalogue.Action.TransferItem)]
    public void A_named_item_action_that_names_an_item_of_the_move_refuses_it(int action)
    {
        using var owner = Owner();
        var before = owner.Version;
        var host = new Host(HandedUp) { ObjectStateAnswer = null };
        host.Names["oid:tome"] = DataName;
        host.Programs[HandedUp] = Program(Do(C(action, N(DataName), (Triggerer, 0), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
        Assert.AreEqual(0, host.StatesAsked.Count);
    }

    [TestMethod]
    public void An_object_state_the_host_cannot_apply_refuses_the_move()
    {
        using var owner = Owner();
        var before = owner.Version;
        var host = new Host(HandedUp) { ObjectStateAnswer = "no such thing" };
        host.Programs[HandedUp] = Program(Do(C(ScrCatalogue.Action.Destroy, (Attachee, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
        Assert.IsFalse(owner.HasItemScriptHandUps);
    }

    [TestMethod]
    public void A_toggle_and_a_rename_of_another_object_are_handed_up_and_the_move_items_own_stay_the_sessions()
    {
        using var owner = Owner();
        var host = new Host(HandedUp) { ObjectStateAnswer = null };
        host.Programs[HandedUp] = Program(Do(C(ScrCatalogue.Action.ToggleState, (Triggerer, 0))), Do(C(ScrCatalogue.Action.ToggleState, (Attachee, 0))), Do(C(ScrCatalogue.Action.Rename, (Triggerer, 0), N(RenamedTo))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
        var states = owner.TakeItemScriptHandUps().Single().ObjectStates;
        CollectionAssert.AreEqual(new[] { (ScrObjectStateChange.ToggleOff, SessionEventKinds.PlayerEntity), (ScrObjectStateChange.Rename, SessionEventKinds.PlayerEntity) },
            states.Select(state => (state.Change, state.Object.Code)).ToArray());
    }

    // ARC-SCRIPT-3597 (#3529): the insert-item run follows the get run of the same pickup; after a change a script could read, it is not made.
    [TestMethod]
    public void A_later_run_after_a_change_a_script_could_read_refuses_the_move()
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var before = owner.Version;
        var host = new Host(HandedUp) { GetScript = HandedUp, ObjectStateAnswer = null };
        host.Programs[HandedUp] = Program(Do(C(ScrCatalogue.Action.Kill, (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
        Assert.IsFalse(owner.HasItemScriptHandUps);
    }

    // ARC-SCRIPT-4091 (ledger IHR1, IHR2): the get run damages the hero; the insert-item run of the same pickup is made when it asks nothing about shared state (item 6050's wield-on after its wield-off),
    // and the requests stay in action order.
    private const int LaterRun = 921;

    private static ScrProgram DamageProgram() => Program(Do(C(ScrCatalogue.Action.Damage, (Triggerer, 0), N(1), N(0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));

    private static Host AfterDamage(ScrProgram later)
    {
        var host = new Host(LaterRun) { GetScript = HandedUp, ObjectStateAnswer = null };
        host.Programs[HandedUp] = DamageProgram();
        host.Programs[LaterRun] = later;
        return host;
    }

    [TestMethod]
    public void A_later_run_that_asks_nothing_shared_follows_a_damage_and_the_requests_keep_their_order()
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var host = AfterDamage(Program(Do(C(ScrCatalogue.Action.ToggleItemInventoryDisplay, (Attachee, 0))), Do(C(ScrCatalogue.Action.Damage, (Triggerer, 0), N(2), N(0))),
            Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
        CollectionAssert.AreEqual(new[] { ScrObjectStateChange.Damage, ScrObjectStateChange.ToggleItemInventoryDisplay, ScrObjectStateChange.Damage },
            owner.TakeItemScriptHandUps().SelectMany(handUp => handUp.ObjectStates).Select(state => state.Change).ToArray());
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a question about shared state")]
    [DataRow(true, DisplayName = "a request that holds later runs back")]
    [DataRow(null, DisplayName = "a global variable read")]
    public void A_later_run_that_depends_on_state_is_still_refused_after_a_damage(bool? request)
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var before = owner.Version;
        var host = AfterDamage(request switch
        {
            true => Program(Do(C(ScrCatalogue.Action.Kill, (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            false => Gated(C(ScrCatalogue.Condition.MonsterGenDisabled, N(GeneratorSlot))),
            null => Program(Do(C(ScrCatalogue.Action.Assign, (LocalVariable, 0), ((byte)ScrValueKind.GlobalVariable, 1))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
        });
        var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
        Assert.IsFalse(owner.HasItemScriptHandUps);
    }

    // IHR2: the damage reads the wearer's damage resistance, which a later run of its move must leave as it was.
    private const int ResistEffect = 239;

    private static SessionEffectDefinition ResistanceEffect => new(ResistEffect,
        [new Arcanum.Data.Characters.EffectChange(Arcanum.Data.Characters.EffectAttributeKind.Resistance, 0, Arcanum.Data.Characters.EffectChangeOperator.Add, -5)]);

    [TestMethod]
    [DataRow(ResistEffect, GameSessionFailure.ItemScriptUnsupported, DisplayName = "a resistance effect")]
    [DataRow(0, GameSessionFailure.None, DisplayName = "another effect")]
    public void A_later_run_that_changes_the_damage_resistance_is_refused_after_a_damage(int resistance, GameSessionFailure expected)
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var host = AfterDamage(Program(Do(C(ScrCatalogue.Action.AddEffect, (Triggerer, 0), N(resistance == 0 ? XpEffect : resistance), N(5))), Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        Assert.AreEqual(expected, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
    }

    [TestMethod]
    public void A_later_move_that_reads_a_variable_before_the_host_applied_a_damage_is_refused()
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get]);
        owner.AttachItemScripts(prototype => prototype == 7800 ? [new(SessionScriptPoint.Examine, LaterRun, 0, 0)] : null);
        var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(entity, new SessionItemKind(SessionItemType.Armor, 7800, 7801, 7802), SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        var host = AfterDamage(Program(Do(C(ScrCatalogue.Action.Assign, (LocalVariable, 0), ((byte)ScrValueKind.GlobalVariable, 1))), Do(C(ScrCatalogue.Action.ReturnRunDefault))));
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.RunItemExamine(owner.Version, entity, host).Failure);
        owner.TakeItemScriptHandUps();
        Assert.AreEqual(GameSessionFailure.None, owner.RunItemExamine(owner.Version, entity, host).Failure);
    }

    [TestMethod]
    [DataRow(3, GameSessionFailure.None, DisplayName = "a scenery's toggle")]
    [DataRow(2, GameSessionFailure.ItemScriptUnsupported, DisplayName = "another object's toggle")]
    public void A_later_move_before_the_host_applied_a_toggle_runs_only_after_a_scenery_s(int type, GameSessionFailure expected)
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get]);
        owner.AttachItemScripts(prototype => prototype == 7800 ? [new(SessionScriptPoint.Examine, LaterRun, 0, 0)] : null);
        var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(entity, new SessionItemKind(SessionItemType.Armor, 7800, 7801, 7802), SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        var host = new Host(LaterRun) { GetScript = HandedUp, ObjectStateAnswer = null, TypeOfContainers = type, Scenery = ["case"] };
        host.Programs[LaterRun] = Program(Do(C(ScrCatalogue.Action.PrintLine, (Triggerer, 0), N(1))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        host.Programs[HandedUp] = host.Programs[ScenerySwitch];
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
        Assert.AreEqual(ScrObjectStateChange.ToggleOff, host.StatesAsked.Single().Single().Change);
        Assert.AreEqual(expected, owner.RunItemExamine(owner.Version, entity, host).Failure);
    }

    [TestMethod]
    public void A_later_run_after_a_change_no_script_reads_runs_and_is_checked_with_it()
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var host = new Host(HandedUp) { GetScript = HandedUp, ObjectStateAnswer = null };
        host.Programs[HandedUp] = Program(Do(C(ScrCatalogue.Action.ToggleItemInventoryDisplay, (Attachee, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
        CollectionAssert.AreEqual(new[] { 1, 2 }, host.StatesAsked.Select(asked => asked.Length).ToArray(), "the second ask counts the first run's request");
        Assert.AreEqual(2, owner.TakeItemScriptHandUps().Sum(handUp => handUp.ObjectStates.Count));
    }

    [TestMethod]
    public void A_later_move_before_the_host_applied_a_readable_change_is_refused_until_it_is_taken()
    {
        using var owner = Owner();
        owner.AttachItemScripts(prototype => prototype == 7800 ? [new(SessionScriptPoint.Examine, HandedUp, 0, 0)] : null);
        var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(entity, new SessionItemKind(SessionItemType.Armor, 7800, 7801, 7802), SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        var host = new Host(HandedUp) { ObjectStateAnswer = null };
        host.Programs[HandedUp] = Program(Do(C(ScrCatalogue.Action.Kill, (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual(GameSessionFailure.None, owner.RunItemExamine(owner.Version, entity, host).Failure);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.RunItemExamine(owner.Version, entity, host).Failure);
        Assert.AreEqual(1, owner.TakeItemScriptHandUps().Count);
        Assert.AreEqual(GameSessionFailure.None, owner.RunItemExamine(owner.Version, entity, host).Failure, "applied, so the next move reads the state as it is");
    }

    // Script 1239 toggles the looped scenery: the session keeps the off flag of an item of the move only (IV25), so ARC-SCRIPT-3597 hands the toggle up; a host that cannot apply it refuses the move whole.
    [TestMethod]
    public void A_toggle_of_the_looped_scenery_is_refused_and_changes_nothing()
    {
        using var owner = Owner();
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(ScenerySwitch));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
    }

    [TestMethod]
    public void A_critter_loop_without_a_named_critter_schedules_nothing()
    {
        using var owner = Owner();
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(CritterCalls) { Critters = ["other"] });
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 0), (picked.Disposition, picked.Failure, owner.QueryScriptCalls().Count));
        using var empty = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, empty.PickUpItem(empty.Version, "oid:tome", Accept, new Host(CritterCalls) { Critters = [] }).Disposition);
        Assert.AreEqual(0, empty.QueryScriptCalls().Count);
    }

    // ARC-SCRIPT-2336 (FK8): the follower focus kinds 2 and 3 of a point 21 script list the triggerer's direct followers, asked of the host's world part.
    [TestMethod]
    public void Every_follower_loop_changes_the_art_of_the_named_follower_of_the_triggerer()
    {
        using var owner = Owner();
        var host = new Host(EveryFollowerScript);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition);
        Assert.AreEqual(new ScrObjectRef(Exterior.RuntimeMap, SessionEventKinds.PlayerEntity), host.Leaders.Single(), "the followers are the triggerer's, the hero's for a pickup");
        Assert.AreEqual(NewArt, (int?)Art(owner, "case"));
        Assert.IsNull(Art(owner, "other"), "a follower with another name keeps its art");
    }

    [TestMethod]
    public void An_any_follower_condition_is_true_when_one_follower_passes()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(AnyFollowerScript)).Disposition);
        Assert.AreEqual((NewArt, NewArt), ((int?)Art(owner, "case"), (int?)Art(owner, "other")), "kind 3 is true because \"case\" is named, so every looped follower changes");
    }

    [TestMethod]
    public void A_triggerer_without_followers_leaves_the_loop_empty()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(EveryFollowerScript) { Followers = [] }).Disposition);
        Assert.IsNull(Art(owner, "case"));
    }

    [TestMethod]
    public void A_container_plan_resets_the_closed_frame_with_the_new_art()
    {
        using var owner = Owner();
        var baseline = new SessionOpenableBaseline(OpenableKind.Container, 0, 0, 3);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(Every) { Openable = baseline }).Disposition);
        Assert.AreEqual(0, owner.QueryOpenable(new SessionOpenable(Exterior, "case"), baseline).Frame, "the action closes the container");
    }

    [TestMethod]
    public void A_quest_state_condition_reads_the_hero_through_the_host()
    {
        using var owner = Owner();
        var host = new Host(Quest);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition);
        Assert.AreEqual((NewArt, NewArt), ((int?)Art(owner, "case"), (int?)Art(owner, "other")), "the state equals the one the script names, so every looped container changes");
        Assert.IsTrue(host.QuestReads.All(read => read.Quest == QuestNumber && read.Object.Code == SessionEventKinds.PlayerEntity), "the hero is the triggerer of a pickup");

        using var other = Owner();
        var different = new Host(Quest) { QuestStateOfHero = 3 };
        Assert.AreEqual(GameSessionDisposition.Changed, other.PickUpItem(other.Version, "oid:tome", Accept, different).Disposition);
        Assert.IsNull(Art(other, "case"), "another state changes nothing");
    }

    [TestMethod]
    public void Get_object_type_reads_the_type_of_the_looped_object_and_assign_object_keeps_it()
    {
        using var typed = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, typed.PickUpItem(typed.Version, "oid:tome", Accept, new Host(Typed)).Disposition);
        Assert.AreEqual((NewArt, (int?)null), ((int?)Art(typed, "case"), (int?)Art(typed, "other")), "only the container of the named type changes");

        using var assigned = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, assigned.PickUpItem(assigned.Version, "oid:tome", Accept, new Host(Assigned)).Disposition);
        Assert.AreEqual((NewArt, (int?)null), ((int?)Art(assigned, "case"), (int?)Art(assigned, "other")), "the object variable holds the looped object the name test and the art change read");
    }

    [TestMethod]
    public void The_dead_condition_reads_the_host_and_the_generator_condition_reads_the_session_table()
    {
        using var dead = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, dead.PickUpItem(dead.Version, "oid:tome", Accept, new Host(DeadGated)).Disposition);
        Assert.AreEqual((NewArt, (int?)null), ((int?)Art(dead, "case"), (int?)Art(dead, "other")), "only the container the host calls dead changes");

        using var open = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, open.PickUpItem(open.Version, "oid:tome", Accept, new Host(GeneratorGated)).Disposition);
        Assert.IsNull(Art(open, "case"), "an unblocked generator slot does not pass the condition");

        using var blocked = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, blocked.ToggleGeneratorBlock(blocked.Version, GeneratorSlot).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, blocked.PickUpItem(blocked.Version, "oid:tome", Accept, new Host(GeneratorGated)).Disposition);
        Assert.AreEqual((NewArt, NewArt), ((int?)Art(blocked, "case"), (int?)Art(blocked, "other")), "a blocked slot passes it for every looped container");
    }

    // The experience gain special (9) with +50: an award of 100 gives 150 under it.
    private static readonly SessionEffectDefinition XpGainEffect = new(XpEffect, [new(EffectAttributeKind.Special, 9, EffectChangeOperator.Add, 50)]);

    private static bool? Blocked(GameSessionOwner owner, int slot = GeneratorSlot) => owner.QueryGeneratorSlot(slot)?.Blocked;

    // ARC-SCRIPT-2378 (IV32–IV35): toggle monster generator (110) in a pickup's insert-item run flips the slot's blocked bit in the move's own revision and survives a save.
    [TestMethod]
    public void Toggle_monster_generator_flips_the_slot_in_the_moves_own_revision()
    {
        using var owner = Owner();
        var before = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ToggleGen)).Disposition);
        Assert.AreEqual((true, before + 1), (Blocked(owner), owner.Version.Revision), "one revision for the pickup and the toggle");
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(true, Blocked(restored), "the blocked bit survives a save");

        using var blocked = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, blocked.ToggleGeneratorBlock(blocked.Version, GeneratorSlot).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, blocked.PickUpItem(blocked.Version, "oid:tome", Accept, new Host(ToggleGen)).Disposition);
        Assert.AreEqual(false, Blocked(blocked), "a blocked slot is cleared");
    }

    [TestMethod]
    public void A_second_toggle_of_the_same_slot_in_one_move_puts_it_back_and_other_slots_are_kept()
    {
        using var twice = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, twice.PickUpItem(twice.Version, "oid:tome", Accept, new Host(ToggleGenTwice)).Disposition);
        Assert.AreEqual(false, Blocked(twice), "two toggles end where they began");

        using var two = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, two.PickUpItem(two.Version, "oid:tome", Accept, new Host(ToggleTwoSlots)).Disposition);
        Assert.AreEqual((false, true), (Blocked(two), Blocked(two, GeneratorSlot + 1)), "the first slot toggled twice, the second once");
    }

    [TestMethod]
    public void A_later_read_in_the_run_sees_the_toggle_and_a_slot_outside_the_table_changes_nothing()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ToggleGenThenRead)).Disposition);
        Assert.AreEqual((true, NewArt, NewArt), (Blocked(owner), (int)Art(owner, "case")!, (int)Art(owner, "other")!), "condition 46 read after the toggle sees the blocked slot");

        using var outside = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, outside.PickUpItem(outside.Version, "oid:tome", Accept, new Host(ToggleGenOutside)).Disposition);
        Assert.IsNull(outside.QueryGeneratorSlot(300), "a slot outside 0..255 changes nothing (0x4BABF0 and 0x4BABD0 test the range)");
    }

    // ARC-SCRIPT-3586: toggle sector blocked is planned for the move's later runs and handed up to the host; a second move of the frame toggles from the pending state.
    [TestMethod]
    public void A_sector_toggle_commits_the_move_and_waits_for_the_host_with_the_state_it_ends_in()
    {
        using var owner = Owner();
        var ran = owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ToggleSector));
        Assert.AreEqual(GameSessionDisposition.Changed, ran.Disposition);
        Assert.IsFalse(owner.QuerySectorBlocked(Exterior, 1, 1), "the host applies it");
        var handUp = owner.TakeItemScriptHandUps().Single();
        Assert.AreEqual(Exterior.RuntimeMap, handUp.Map);
        Assert.AreEqual((ScrWorldChange.SectorBlocked, 1, 1, true), (handUp.Effects.WorldChanges[0].Change, handUp.Effects.WorldChanges[0].A, handUp.Effects.WorldChanges[0].B, handUp.Effects.WorldChanges[0].Blocked));

        using var twice = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, twice.PickUpItem(twice.Version, "oid:tome", Accept, new Host(ToggleSectorTwice)).Disposition);
        var changes = twice.TakeItemScriptHandUps().Single().Effects.WorldChanges;
        CollectionAssert.AreEqual(new[] { true, false }, changes.Select(change => change.Blocked).ToArray(), "the second toggle reads the first");
    }

    // Two moves before the host takes anything: the examine of two made items, each with its own script.
    private static InventoryMutationResult TwoMoves(GameSessionOwner owner, int firstScript, int secondScript, Host host)
    {
        owner.AttachItemScripts(prototype => prototype is 7900 or 7901 ? [new(SessionScriptPoint.Examine, prototype == 7900 ? firstScript : secondScript, 0, 0)] : null);
        var made = new[] { 7900, 7901 }.Select(prototype =>
        {
            var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
            owner.CreateMadeItem(new(entity, new(SessionItemType.Armor, prototype, 7801, 7802), SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
            return entity;
        }).ToArray();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RunItemExamine(owner.Version, made[0], host).Disposition);
        return owner.RunItemExamine(owner.Version, made[1], host);
    }

    [TestMethod]
    public void A_later_move_reads_the_hand_ups_the_host_has_not_applied()
    {
        using var sector = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, TwoMoves(sector, ToggleSector, ToggleSector, new Host(ToggleSector)).Disposition);
        CollectionAssert.AreEqual(new[] { true, false }, sector.TakeItemScriptHandUps().SelectMany(handUp => handUp.Effects.WorldChanges).Select(change => change.Blocked).ToArray());

        using var create = Owner();
        var host = new Host(MakeObject) { CreationAnswer = null };
        Assert.AreEqual(GameSessionDisposition.Changed, TwoMoves(create, MakeObject, MakeObject, host).Disposition);
        Assert.AreEqual(2, host.CreationsAsked, "the waiting creation is checked with the new one");

        using var scheme = Owner(withExperience: true, experience: 999);
        var refused = TwoMoves(scheme, SpendAndOpen, GiveBig, new Host(SpendAndOpen));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), (refused.Disposition, refused.Failure));
    }

    // ARC-SCRIPT-3586: create object is checked by the world host before anything applies, then handed up.
    [TestMethod]
    public void A_create_object_the_world_host_can_make_is_handed_up_and_one_it_cannot_refuses_the_move()
    {
        using var owner = Owner();
        var host = new Host(MakeObject) { CreationAnswer = null };
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition);
        Assert.AreEqual(1, host.CreationsAsked);
        Assert.AreEqual(1, owner.TakeItemScriptHandUps().Single().Effects.Creations.Count);

        using var refused = Owner();
        var before = refused.Version;
        var result = refused.PickUpItem(before, "oid:tome", Accept, new Host(MakeObject) { CreationAnswer = "no world" });
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (result.Disposition, result.Failure, refused.Version));
        Assert.IsFalse(refused.HasItemScriptHandUps);
    }

    [TestMethod]
    public void Ammunition_schematic_and_scheme_requests_are_handed_up()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(SpendAndOpen)).Disposition);
        var effects = owner.TakeItemScriptHandUps().Single().Effects;
        Assert.AreEqual((1, 1, 1), (effects.AmmoUses.Count, effects.Schematics.Count, effects.Schemes.Count));
    }

    // ARC-SCRIPT-3586: the host sets a scheme after the commit, so an award of the move that raises a level after it is refused; a scheme after the award is in the original's order.
    [TestMethod]
    public void A_level_raising_award_after_a_hero_scheme_refuses_the_move()
    {
        using var owner = Owner(withExperience: true, experience: 999);
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(SchemeThenAward));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));

        using var after = Owner(withExperience: true, experience: 999);
        Assert.AreEqual(GameSessionDisposition.Changed, after.PickUpItem(after.Version, "oid:tome", Accept, new Host(AwardThenScheme)).Disposition);
        Assert.AreEqual(1, after.TakeItemScriptHandUps().Count);
    }

    // ARC-SCRIPT-2426 (IV36-IV39): distance between of a looped critter and the hero reads the host's locations (the larger axis difference, HW3) and the move goes on in its one revision.
    [TestMethod]
    public void Distance_between_reads_the_locations_of_its_two_objects_from_the_host()
    {
        using var owner = Owner();
        var before = owner.Version.Revision;
        var host = new Host(DistanceToHero);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition);
        Assert.AreEqual(((uint?)30, (uint?)60, before + 1), (Art(owner, "case"), Art(owner, "other"), owner.Version.Revision), "|dx| 10, |dy| 30 and |dx| 20, |dy| 60: the larger difference of each");
        CollectionAssert.AreEqual(new[] { "case", SessionEventKinds.PlayerEntity, "other", SessionEventKinds.PlayerEntity }, host.PlaceReads.Select(read => read.Code).ToArray(), "each distance asks its first object, then its second");
    }

    // The item reads its own (stale) location field, never the holder's (IV2, IV38): the host decides what that tile is; the session only asks.
    [TestMethod]
    public void Distance_between_an_item_and_the_hero_asks_the_host_for_the_items_own_location()
    {
        using var owner = Owner();
        var host = new Host(DistanceItemToHero);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition);
        Assert.AreEqual(((uint?)190, (uint?)190), (Art(owner, "case"), Art(owner, "other")), "(300, 200) to (110, 80): 190 on the x axis");
        CollectionAssert.Contains(host.PlaceReads.Select(read => read.Code).ToArray(), "oid:tome");
    }

    // An object the host cannot place stops the run as an absent one does: the session refuses the move and nothing is applied (IV39).
    [TestMethod]
    public void Distance_between_an_object_the_host_cannot_place_refuses_the_move()
    {
        using var owner = Owner();
        var before = owner.Version;
        var host = new Host(DistanceToHero);
        host.Places.Remove("other");
        var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
        Assert.IsNull(Art(owner, "case"), "the first container's art change is not applied either");
    }

    private static int Points(GameSessionOwner owner) => owner.QueryHeroExperience()!.Experience;

    // ARC-SCRIPT-2374 (IV18, IV19): set PC quest state of the hero in a pickup's insert-item run changes the quest log in the move's own revision, survives a save, and a completion pays the quest's experience.
    [TestMethod]
    public void Set_pc_quest_state_writes_the_hero_quest_in_the_moves_own_revision()
    {
        using var owner = Owner(withExperience: true);
        var before = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(SetQuest)).Disposition);
        Assert.AreEqual((SessionQuestState.Accepted, before + 1), (owner.QueryQuest(1004)!.Value.Effective, owner.Version.Revision), "one revision for the pickup and the quest write");
        Assert.AreEqual(0, Points(owner));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())), RestoreOptions() with { Experience = ExperienceStateTests.Rules() });
        Assert.AreEqual(SessionQuestState.Accepted, restored.QueryQuest(1004)!.Value.Effective, "the quest survives a save");

        using var done = Owner(withExperience: true);
        Assert.AreEqual(GameSessionDisposition.Changed, done.PickUpItem(done.Version, "oid:tome", Accept, new Host(CompleteQuest)).Disposition);
        Assert.AreEqual((SessionQuestState.Completed, SessionQuestState.Completed, 700), (done.QueryQuest(1004)!.Value.Effective, done.QueryGlobalQuest(1004), Points(done)), "a completion completes it for everyone and pays the quest's experience");
    }

    // ARC-SCRIPT-2410 (IV19): the original applies a quest write as the run goes, so a read after it in the same run (a call-ex callee's write included) answers the written state, not the one the move began with.
    [TestMethod]
    public void A_quest_read_after_a_quest_write_of_the_same_run_answers_the_written_state()
    {
        foreach (var script in new[] { SetThenRead, SetCallRead })
        {
            using var owner = Owner();
            var host = new Host(script) { QuestStateOfHero = 0 };
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Disposition, $"script {script}");
            Assert.AreEqual(SessionQuestState.Accepted, owner.QueryQuest(1004)!.Value.Effective);
            Assert.AreEqual((NewArt, NewArt), ((int?)Art(owner, "case"), (int?)Art(owner, "other")), $"script {script}: the read saw the write, so the art changed");
            Assert.AreEqual(0, host.QuestReads.Count, "the planned state answers, the host is not asked");
        }
    }

    [TestMethod]
    public void A_run_ended_with_its_effects_dropped_after_a_quest_write_refuses_the_move()
    {
        using var owner = Owner(withExperience: true);
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(SetThenStop));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before, 0), (refused.Disposition, refused.Failure, owner.Version, Points(owner)));
        Assert.IsNull(owner.QueryQuest(1004));
    }

    [TestMethod]
    public void A_quest_write_names_the_hero_only_and_a_botched_or_ended_quest_stays()
    {
        using var item = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, item.PickUpItem(item.Version, "oid:tome", Accept, new Host(SetOnItem)).Disposition);
        Assert.IsNull(item.QueryQuest(1004), "an item is no PC: the original's function does nothing for it");
        Assert.AreEqual(SessionQuestState.Accepted, item.QueryGlobalQuest(1004));

        using var ended = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, ended.SetQuestState(ended.Version, 1004, SessionQuestState.Botched).Disposition);
        var revision = ended.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, ended.PickUpItem(ended.Version, "oid:tome", Accept, new Host(CompleteQuest)).Disposition);
        Assert.AreEqual((SessionQuestState.Botched, revision + 1), (ended.QueryQuest(1004)!.Value.Effective, ended.Version.Revision), "a botched quest takes no completion; the pickup is the move's one revision");
    }

    [TestMethod]
    public void Give_quest_experience_gives_the_level_experience_and_a_second_award_in_the_move_follows()
    {
        using var small = Owner(withExperience: true);
        Assert.AreEqual(GameSessionDisposition.Changed, small.PickUpItem(small.Version, "oid:tome", Accept, new Host(GiveSmall)).Disposition);
        Assert.AreEqual(700, Points(small));

        // Without tables the award is nothing (the use host skips it): the pickup goes on.
        using var none = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, none.PickUpItem(none.Version, "oid:tome", Accept, new Host(GiveSmall)).Disposition);

        // Two awards in a move (700 and 700) apply in order over the hero as the first left it: the second passes the level (1010), the move's last award (ARC-SCRIPT-2410, ARC-SCRIPT-2394).
        foreach (var script in new[] { GiveTwice, SetThenGive })
        {
            using var owner = Owner(withExperience: true);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(script)).Disposition, $"script {script}");
            Assert.IsTrue(owner.HasUnappliedItemRunEffects, "ARC-SCRIPT-3599: an award with a follower step waits for the host, so no save is taken");
            Assert.AreEqual((1400, 2, 1), (Points(owner), owner.QueryHero()!.Level, owner.TakeItemScriptAwards().Count), $"script {script}: both awards are given, the level written once");
        }
    }

    // ARC-SCRIPT-2410 (IV20): a second award is planned over the hero as the first left it, level-free awards apply in order; the second reads the hero as the first left it (it may raise the level, as the move's last award), and none is planned over a level-raising one.
    [TestMethod]
    public void A_second_award_in_one_move_applies_in_order_and_none_follows_one_that_raises_the_level()
    {
        var rules = ExperienceStateTests.SmallQuestRules();
        foreach (var script in new[] { GiveTwice, SetThenGive })
        {
            using var owner = Owner(rules: rules);
            var before = owner.Version.Revision;
            Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(script)).Disposition, $"script {script}");
            Assert.AreEqual((200, 1, before + 1), (Points(owner), owner.QueryHero()!.Level, owner.Version.Revision), $"script {script}: two awards of 100, one revision");
        }
        using var done = Owner(rules: rules);
        Assert.AreEqual(GameSessionDisposition.Changed, done.PickUpItem(done.Version, "oid:tome", Accept, new Host(SetThenGive)).Disposition);
        Assert.AreEqual(SessionQuestState.Completed, done.QueryQuest(1004)!.Value.Effective);

        // At 900 points the first award (to 1000) is level-free and the second (to 1100) raises the level, the move's last award: applied, and queued for the host (ARC-SCRIPT-2394).
        using var edge = Owner(rules: rules, experience: 900);
        Assert.AreEqual(GameSessionDisposition.Changed, edge.PickUpItem(edge.Version, "oid:tome", Accept, new Host(GiveTwice)).Disposition);
        Assert.AreEqual((1100, 2, 1), (Points(edge), edge.QueryHero()!.Level, edge.TakeItemScriptAwards().Count), "the second award read the hero as the first left it (1000) and wrote the level");

        // At 950 the first award raises the level: a further award is not planned over it (the scheme's purchases read the stats the first changed), refused with nothing applied.
        using var raised = Owner(rules: rules, experience: 950);
        var version = raised.Version;
        var refused = raised.PickUpItem(version, "oid:tome", Accept, new Host(GiveTwice));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, version, 950), (refused.Disposition, refused.Failure, raised.Version, Points(raised)));
        using var single = Owner(rules: rules, experience: 900);
        Assert.AreEqual(GameSessionDisposition.Changed, single.PickUpItem(single.Version, "oid:tome", Accept, new Host(GiveSmall)).Disposition);
        Assert.AreEqual(1000, Points(single), "one award alone stays under the level");
    }

    // ARC-SCRIPT-2410 (IV20): the award reads the hero's experience gain effect as the actions before it left the list: an effect change that follows the award in the run leaves it alone, one that precedes it in the same run is refused.
    [TestMethod]
    public void An_award_reads_the_experience_gain_effect_in_action_order()
    {
        var rules = ExperienceStateTests.SmallQuestRules();
        using var after = Owner(rules: rules);
        Assert.AreEqual(GameSessionDisposition.Changed, after.PickUpItem(after.Version, "oid:tome", Accept, new Host(GiveThenXp)).Disposition);
        Assert.AreEqual(100, Points(after), "the award came before the effect: no gain bonus");
        Assert.IsTrue(after.QueryHeroEffects()!.Effects.Any(e => e.Number == XpEffect));

        using var before = Owner(rules: rules);
        var version = before.Version;
        var refused = before.PickUpItem(version, "oid:tome", Accept, new Host(XpThenGive));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, version, 0), (refused.Disposition, refused.Failure, before.Version, Points(before)), "the effect comes before the award in the same run: the run's collected change is not known to the award");
        Assert.IsFalse(before.QueryHeroEffects()!.Effects.Any(e => e.Number == XpEffect));
    }

    // ARC-SCRIPT-2394 (IV20): an award that raises the hero's level is applied with the level written and queued for the host (the level-up messages, the followers' step); one that does not raise a level queues its follower step too.
    [TestMethod]
    public void An_award_that_raises_a_level_is_applied_and_queued_for_the_host()
    {
        foreach (var script in new[] { GiveBig, CompleteBig })
        {
            using var owner = Owner(withExperience: true);
            var before = owner.Version.Revision;
            var moved = owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(script));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, before + 1), (moved.Disposition, moved.Failure, owner.Version.Revision), $"script {script}: the pickup is the move's one revision");
            var hero = owner.QueryHeroExperience()!;
            Assert.AreEqual((1300, 2), (hero.Experience, hero.Level), $"script {script}: the experience is added and the level written");
            var awards = owner.TakeItemScriptAwards();
            Assert.AreEqual(1, awards.Count);
            Assert.IsTrue(awards[0].LevelsGained == 1 && awards[0].Followers is not null && awards[0].LevelUps is { Count: 1 }, "the level step and the level-up message reach the host");
            Assert.AreEqual(0, owner.TakeItemScriptAwards().Count, "taken once");
            using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())), RestoreOptions() with { Experience = ExperienceStateTests.Rules() });
            Assert.AreEqual(2, restored.QueryHeroExperience()!.Level, "the level survives a save");
        }
        using var small = Owner(withExperience: true);
        Assert.AreEqual(GameSessionDisposition.Changed, small.PickUpItem(small.Version, "oid:tome", Accept, new Host(GiveSmall)).Disposition);
        Assert.IsTrue(small.TakeItemScriptAwards().All(award => award.LevelsGained == 0 && award.LevelUps is null), "an award that writes no level carries no message");
    }

    [TestMethod]
    public void A_refused_or_unchanged_move_queues_no_award()
    {
        // The first award (950 + 100) raises the level: a further award is not planned over it and the move is refused.
        using var owner = Owner(rules: ExperienceStateTests.SmallQuestRules(), experience: 950);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(GiveTwice)).Failure);
        Assert.AreEqual(0, owner.TakeItemScriptAwards().Count);
    }

    [TestMethod]
    public void A_stat_read_after_a_level_raising_award_refuses_the_move_and_one_before_it_passes()
    {
        using var after = Owner(withExperience: true);
        var before = after.Version;
        var refused = after.PickUpItem(before, "oid:tome", Accept, new Host(GiveThenStat));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before, 0), (refused.Disposition, refused.Failure, after.Version, Points(after)), "the run read the level the award has raised in the original");
        Assert.AreEqual(0, after.TakeItemScriptAwards().Count);

        using var first = Owner(withExperience: true);
        var passed = first.PickUpItem(first.Version, "oid:tome", Accept, new Host(StatThenGive));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 2), (passed.Disposition, passed.Failure, first.QueryHeroExperience()!.Level), "a read before the award sees the level the session holds");

        // The power ratio is the aptitude, which the points an auto-level scheme buys move: the same order rule.
        using var ratio = Owner(withExperience: true);
        var ratioBefore = ratio.Version;
        var ratioRefused = ratio.PickUpItem(ratioBefore, "oid:tome", Accept, new Host(GiveThenRatio));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, ratioBefore), (ratioRefused.Disposition, ratioRefused.Failure, ratio.Version));
        using var ratioFirst = Owner(withExperience: true);
        var ratioPassed = ratioFirst.PickUpItem(ratioFirst.Version, "oid:tome", Accept, new Host(RatioThenGive));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (ratioPassed.Disposition, ratioPassed.Failure), "a ratio read before the award is the move's order");
    }

    [TestMethod]
    public void A_quest_number_outside_the_log_refuses_the_move()
    {
        using var owner = Owner();
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(SetInvalid));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
    }

    [TestMethod]
    public void A_quest_state_object_type_or_death_the_host_cannot_answer_refuses_the_move()
    {
        foreach (var host in new Host[] { new(Typed) { TypeOfContainers = null }, new(DeadGated) { DeadCase = null }, new(Quest) { QuestStateOfHero = null } })
        {
            using var owner = Owner();
            var before = owner.Version;
            var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
            Assert.IsNull(Art(owner, "case"));
        }
    }

    [TestMethod]
    public void A_move_the_host_cannot_answer_is_refused_and_changes_nothing()
    {
        foreach (var host in new Host[] { new(Every) { Vicinity = null }, new(ScenerySweep) { Scenery = null }, new(CritterCalls) { Critters = null }, new(EveryFollowerScript) { Followers = null }, new(Every) { Plans = false }, new(Every) { Names = [] }, new(Twice) })
        {
            using var owner = Owner();
            var before = owner.Version;
            var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), (refused.Disposition, refused.Failure));
            Assert.AreEqual(before, owner.Version);
            Assert.IsNull(Art(owner, "case"));
        }
    }

    [TestMethod]
    public void A_host_without_a_world_part_refuses_the_script()
    {
        using var owner = Owner();
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new WorldlessHost(new Host(Every)));
        Assert.AreEqual((GameSessionFailure.ItemScriptUnsupported, before), (refused.Failure, owner.Version));
        Assert.IsNull(Art(owner, "case"));
    }

    [TestMethod]
    public void A_plan_that_returns_the_art_its_map_data_gives_writes_no_record()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(Every) { PlanBaseline = true }).Disposition);
        Assert.IsNull(Art(owner, "case"), "the baseline id clears the record, as SetObjectArt does");
    }

    private static bool Off(GameSessionOwner owner, bool dataOff = false) => owner.QueryItemOff(Exterior, "oid:tome", dataOff);

    [TestMethod]
    public void A_toggle_state_of_the_attachee_switches_the_item_off_in_the_moves_revision_and_the_save_keeps_it()
    {
        using var owner = Owner();
        var before = owner.Version;
        var picked = owner.PickUpItem(before, "oid:tome", Accept, new Host(ToggleSelf));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(before.Revision + 1, owner.Version.Revision, "one revision for the whole move");
        Assert.IsTrue(Off(owner));
        Assert.AreEqual(1, owner.QueryObjectChange(Exterior, SessionItemOff.Key("oid:tome")));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.IsTrue(Off(restored), "the off flag survives a save");
    }

    [TestMethod]
    public void Two_toggles_in_one_run_leave_the_item_as_it_was_and_write_no_record()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ToggleSelfTwice)).Failure);
        Assert.IsFalse(Off(owner));
        Assert.IsNull(owner.QueryObjectChange(Exterior, SessionItemOff.Key("oid:tome")));
    }

    [TestMethod]
    public void A_toggle_of_an_item_the_data_stores_off_switches_it_on_with_an_explicit_record()
    {
        using var owner = Owner();
        Assert.IsTrue(Off(owner, dataOff: true), "no record: the data's bit");
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ToggleSelf) { DataOff = true }).Failure);
        Assert.IsFalse(Off(owner, dataOff: true));
        Assert.AreEqual(0, owner.QueryObjectChange(Exterior, SessionItemOff.Key("oid:tome")));
    }

    [TestMethod]
    public void A_toggle_the_session_cannot_keep_is_refused_and_changes_nothing()
    {
        // The host has no row for the item, or the object is the hero (the item set keeps no flag of a critter).
        foreach (var host in new Host[] { new(ToggleSelf) { DataOff = null }, new(ToggleHero) })
        {
            using var owner = Owner();
            var before = owner.Version;
            var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
            Assert.IsFalse(Off(owner));
        }
    }

    // The stubs of the run's host adapter throw for what the item set must never ask; a widening of the set has to answer them first.
    [TestMethod]
    public void The_item_set_keeps_to_the_questions_the_session_answers()
    {
        var set = SessionItemScripts.OwnAdmission;
        foreach (var action in new[] { ScrCatalogue.Action.GetLocation, ScrCatalogue.Action.FloatLine, ScrCatalogue.Action.TransformObject })
            Assert.IsFalse(set.Actions.Contains(action), $"action {action}");
        foreach (var condition in new[] { ScrCatalogue.Condition.HasItemNamed, ScrCatalogue.Condition.WithinRange })
            Assert.IsFalse(set.Conditions.Contains(condition), $"condition {condition}");
        // The adapter answers IScrGroupQueries for the follower kinds only (ARC-SCRIPT-2336): the group kinds 13 and 14 (followers plus the triggerer) stay out until a slice reads them for the item host.
        foreach (var kind in new[] { ScrFocusKind.EveryoneInGroup, ScrFocusKind.AnyoneInGroup })
            Assert.IsFalse(set.FocusKinds.Contains(kind), $"focus {kind}");
        // ARC-SCRIPT-2376 (IV25): the scenery and critter vicinity kinds are answered by the host's world part now, and call script in stays admitted.
        foreach (var kind in new[] { ScrFocusKind.EverySceneryInVicinity, ScrFocusKind.AnySceneryInVicinity, ScrFocusKind.EveryoneInVicinity, ScrFocusKind.AnyoneInVicinity })
            Assert.IsTrue(set.FocusKinds.Contains(kind), $"focus {kind}");
        Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.CallScriptIn));
        // ARC-SCRIPT-2426 (IV36): distance between is answered by the host's world part (the locations of its two objects) now.
        Assert.IsTrue(set.Actions.Contains(ScrCatalogue.Action.DistanceBetween));
        // ARC-SCRIPT-2347 (IV13): the quest state condition, assign object and get object type are answered by the host's world part now.
        Assert.IsTrue(set.Conditions.Contains(ScrCatalogue.Condition.PcQuestState) && set.Actions.Contains(ScrCatalogue.Action.AssignObject) && set.Actions.Contains(ScrCatalogue.Action.GetObjectType));
        Assert.IsTrue(set.IsSubsetOf(ScrAdmissionSet.Latest));
    }

    // ARC-SCRIPT-2375 (IV28): get and set story state of a point 21 script.
    [TestMethod]
    public void A_set_story_state_raises_the_number_in_the_moves_revision_and_the_save_keeps_it()
    {
        using var owner = Owner();
        var before = owner.Version;
        var picked = owner.PickUpItem(before, "oid:tome", Accept, new Host(StoryRaise));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(before.Revision + 1, owner.Version.Revision, "one revision for the whole move");
        Assert.AreEqual(19, owner.QueryStoryState());
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(19, restored.QueryStoryState());
    }

    [TestMethod]
    public void A_set_story_state_below_the_current_number_changes_nothing_and_the_number_never_falls()
    {
        using var owner = Owner();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.RaiseStoryState(owner.Version, 25).Disposition);
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(StoryRaise)).Failure);
        Assert.AreEqual(25, owner.QueryStoryState());
    }

    [TestMethod]
    public void A_run_reads_the_story_state_it_raised_and_a_rumor_follows_for_the_hero()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(StoryReadBack)).Failure);
        Assert.AreEqual(5, owner.QueryStoryState());
        Assert.IsNotNull(owner.QueryRumor(RumorNumber), "the condition that read 5 held");
    }

    // ARC-SCRIPT-2375 (IV29): set rumor (SS4): the hero learns it at the game time; any other object's request does nothing.
    [TestMethod]
    public void A_set_rumor_for_the_hero_is_learned_in_the_moves_revision_and_the_save_keeps_it()
    {
        using var owner = Owner();
        var before = owner.Version;
        Assert.IsNull(owner.QueryRumor(RumorNumber));
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(before, "oid:tome", Accept, new Host(RumorOfHero)).Failure);
        Assert.AreEqual(before.Revision + 1, owner.Version.Revision, "one revision for the whole move");
        var learned = owner.QueryRumor(RumorNumber);
        Assert.IsNotNull(learned);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(learned, restored.QueryRumor(RumorNumber));
    }

    [TestMethod]
    public void A_set_rumor_for_an_object_that_is_not_the_hero_learns_nothing_and_does_not_refuse_the_move()
    {
        using var owner = Owner();
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(RumorOfItem));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.IsNull(owner.QueryRumor(RumorNumber));
    }

    [TestMethod]
    public void A_set_rumor_outside_the_sessions_range_refuses_the_move_and_changes_nothing()
    {
        using var owner = Owner();
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(RumorOutOfRange));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
    }

    private static MapChangeKey DialogKey(string code, string part) => MapChangeKey.ForEntity(code, "dialog." + part);
    private static long? DialogChange(GameSessionOwner owner, string code, string part) => owner.QueryObjectChange(Exterior, DialogKey(code, part));

    // ARC-SCRIPT-2432 (IV40): change script (99) of an object that is not an item of the move, planned by the host as the critter's map changes in the move's own revision.
    [TestMethod]
    public void A_change_script_of_a_looped_critter_writes_its_dialog_slot_in_the_moves_revision_and_the_save_keeps_it()
    {
        using var owner = Owner();
        var before = owner.Version;
        var host = new Host(ChangeLooped) { KeptCritters = { ["other"] = new(0, 0, 0) } };
        var picked = owner.PickUpItem(before, "oid:tome", Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(before.Revision + 1, owner.Version.Revision, "one revision for the whole move");
        foreach (var code in new[] { "case", "other" }) Assert.AreEqual((long)ChangedTo, DialogChange(owner, code, "script"), code);
        Assert.AreEqual((5L, 6L), (DialogChange(owner, "case", "lf"), DialogChange(owner, "case", "ctr")), "the held flags and counters stay");
        Assert.AreEqual(2, host.PlannedSlots.Count);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual((long)ChangedTo, DialogChange(restored, "case", "script"), "the slot survives a save");
    }

    [TestMethod]
    public void A_second_change_of_the_same_point_in_one_run_leaves_the_last_number()
    {
        using var owner = Owner();
        var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(ChangeThenRead) { KeptCritters = { ["other"] = new(0, 0, 0) } });
        Assert.AreEqual(GameSessionFailure.None, picked.Failure);
        Assert.AreEqual((long)ChangedTo + 1, DialogChange(owner, "case", "script"));
    }

    [TestMethod]
    public void A_change_script_of_an_object_the_host_cannot_keep_refuses_the_move_and_changes_nothing()
    {
        using var owner = Owner();
        var before = owner.Version;
        // "other" is looped too but the host keeps no slot for it: the whole move is refused, "case" included.
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(ChangeUnkept));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
        Assert.IsNull(DialogChange(owner, "case", "script"));
        // The hero's attachment has no home either.
        var hero = owner.PickUpItem(before, "oid:tome", Accept, new Host(ChangeHero));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), (hero.Disposition, hero.Failure));
    }

    // ARC-SCRIPT-2469 (IV40): the get run changes the dialog point of the looped critters, the insert-item run of the same move reads it before the commit writes it.
    [TestMethod]
    public void A_later_run_of_the_move_reads_the_pending_change_script_of_an_earlier_run()
    {
        using var owner = Owner(withExperience: true, scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var before = owner.Version;
        var picked = owner.PickUpItem(before, "oid:tome", Accept, new Host(CallDialogOfLooped) { GetScript = ChangeLooped, KeptCritters = { ["other"] = new(0, 0, 0) } });
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(SessionQuestState.Accepted, owner.QueryQuest(1004)!.Value.Effective, "the insert-item run called the changed number, not the held one (script 1000 is not installed)");
        Assert.AreEqual(before.Revision + 1, owner.Version.Revision, "one revision for the whole move");

        // The control: without the earlier change the held slot (script 1000) is not installed and the call does nothing.
        using var control = Owner(withExperience: true);
        Assert.AreEqual(GameSessionFailure.None, control.PickUpItem(control.Version, "oid:tome", Accept, new Host(CallDialogOfLooped)).Failure);
        Assert.IsNull(control.QueryQuest(1004), "no run called a script, no quest record");
    }

    [TestMethod]
    public void A_later_run_changing_the_same_point_ends_on_the_later_number_and_keeps_the_held_flags()
    {
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var host = new Host(ChangeLater) { GetScript = ChangeLooped, KeptCritters = { ["other"] = new(0, 0, 0) } };
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, host).Failure);
        Assert.AreEqual((long)ChangedTo + 1, DialogChange(owner, "case", "script"), "the later number wins");
        Assert.AreEqual((5L, 6L), (DialogChange(owner, "case", "lf"), DialogChange(owner, "case", "ctr")), "the flags and counters of the held slot stay through both runs");
        Assert.AreEqual(4, host.PlannedSlots.Count, "each run planned each critter's slot");
        Assert.AreEqual(new ScrSlot(ChangedTo + 1, 5, 6), host.PlannedSlots[2].Slot, "the later run's plan for \"case\" carries the later number with the held flags and counters");
    }

    [TestMethod]
    public void A_host_without_a_slot_plan_refuses_a_change_script_of_another_object()
    {
        using var owner = Owner();
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new WorldlessHost(new Host(ChangeLooped)));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
    }

    // ARC-SCRIPT-2375 (IV30): rename (92, CQ5) writes the name number of an item of the move.
    private static long? Renamed(GameSessionOwner owner) => owner.QueryObjectChange(Exterior, SessionItemName.Key("oid:tome"));

    [TestMethod]
    public void A_rename_of_the_attachee_item_writes_its_name_number_in_the_moves_revision_and_the_save_keeps_it()
    {
        using var owner = Owner();
        var before = owner.Version;
        var picked = owner.PickUpItem(before, "oid:tome", Accept, new Host(RenameSelf));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        Assert.AreEqual(before.Revision + 1, owner.Version.Revision, "one revision for the whole move");
        Assert.AreEqual(RenamedTo, (int?)Renamed(owner));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(RenamedTo, (int?)Renamed(restored), "the name number survives a save");
    }

    [TestMethod]
    public void A_rename_to_the_number_the_data_gives_writes_no_record_and_a_second_rename_follows_the_first()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(RenameSelf) { NameInData = RenamedTo }).Failure);
        Assert.IsNull(Renamed(owner), "the data's number clears the record");
        using var twice = Owner();
        Assert.AreEqual(GameSessionFailure.None, twice.PickUpItem(twice.Version, "oid:tome", Accept, new Host(RenameSelfTwice)).Failure);
        Assert.AreEqual(RenamedTo + 1, (int?)Renamed(twice), "the last rename of the run stands");
    }

    [TestMethod]
    public void A_rename_the_session_cannot_keep_is_refused_and_changes_nothing()
    {
        // The host reads no data name for the item (a made item has no row), or the object is the hero (its name number is not modelled).
        foreach (var host in new Host[] { new(RenameSelf) { NameInData = null }, new(RenameHero) })
        {
            using var owner = Owner();
            var before = owner.Version;
            var refused = owner.PickUpItem(before, "oid:tome", Accept, host);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
            Assert.IsNull(Renamed(owner));
        }
    }

    [TestMethod]
    public void The_story_rumor_and_rename_commands_are_in_the_item_set_and_the_dialog_stays_out()
    {
        var set = SessionItemScripts.OwnAdmission;
        foreach (var action in new[] { ScrCatalogue.Action.GetStoryState, ScrCatalogue.Action.SetStoryState, ScrCatalogue.Action.SetRumor, ScrCatalogue.Action.Rename })
            Assert.IsTrue(set.Actions.Contains(action), $"action {action}");
        Assert.IsFalse(set.Actions.Contains(ScrCatalogue.Action.Dialog));
    }


    // ARC-SCRIPT-2377 (IV44, PG5): random (37) in an insert-item run draws from the session's own generator, one revision for the pickup and the draws, and the save keeps the position.
    [TestMethod]
    public void Random_draws_from_the_session_generator_in_the_moves_own_revision()
    {
        using var owner = Owner();
        var at = owner.QueryRandom();
        var probe = new Arcanum.Simulation.Randomness.SeededRandom(at.Seed, at.Draws);
        Assert.IsTrue(probe.TryNext(1, 1000, out var expected));
        var before = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(RandomRoll)).Disposition);
        Assert.AreEqual((expected, expected, at.Draws + 1, before + 1), ((int)Art(owner, "case")!, (int)Art(owner, "other")!, owner.QueryRandom().Draws, owner.Version.Revision), "the number is the generator's next draw");
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(owner.QueryRandom(), restored.QueryRandom(), "the position survives a save");
    }

    [TestMethod]
    public void Two_draws_of_one_run_continue_one_sequence()
    {
        using var owner = Owner();
        var at = owner.QueryRandom();
        var probe = new Arcanum.Simulation.Randomness.SeededRandom(at.Seed, at.Draws);
        Assert.IsTrue(probe.TryNext(1, 1000, out _));
        Assert.IsTrue(probe.TryNext(1, 1000, out var second));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(RandomTwice)).Disposition);
        Assert.AreEqual((second, at.Draws + 2), ((int)Art(owner, "case")!, owner.QueryRandom().Draws));
    }

    [TestMethod]
    public void A_refused_move_spends_no_draw_and_a_generator_at_its_end_refuses_the_move()
    {
        using var owner = Owner();
        var at = owner.QueryRandom();
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, new Host(RandomThenRefuse));
        Assert.AreEqual((GameSessionDisposition.Rejected, before, at), (refused.Disposition, owner.Version, owner.QueryRandom()), "the draw of a refused move is not kept");
        Assert.IsNull(Art(owner, "case"));

        using var spent = Owner();
        Assert.IsTrue(spent.RestoreRandom(new(spent.QueryRandom().Seed, long.MaxValue)));
        var version = spent.Version;
        var exhausted = spent.PickUpItem(version, "oid:tome", Accept, new Host(RandomRoll));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.RandomExhausted, version), (exhausted.Disposition, exhausted.Failure, spent.Version));
    }

    // ARC-SCRIPT-2377 (IV45, CQ1, CQ2): get social class and get origin answer from the host's world part for each object they name.
    [TestMethod]
    public void Get_social_class_and_origin_read_the_host_per_object()
    {
        using var social = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, social.PickUpItem(social.Version, "oid:tome", Accept, new Host(SocialRead)).Disposition);
        Assert.AreEqual((7, 9), ((int)Art(social, "case")!, (int)Art(social, "other")!));
        using var origin = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, origin.PickUpItem(origin.Version, "oid:tome", Accept, new Host(OriginRead)).Disposition);
        Assert.AreEqual((3, 4), ((int)Art(origin, "case")!, (int)Art(origin, "other")!));
        using var hero = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, hero.PickUpItem(hero.Version, "oid:tome", Accept, new Host(SocialOfHero)).Disposition);
        Assert.AreEqual((0, 0), ((int)Art(hero, "case")!, (int)Art(hero, "other")!), "the hero reads 0");
    }

    [TestMethod]
    public void A_social_class_the_host_cannot_answer_refuses_the_move()
    {
        var host = new Host(SocialRead);
        host.SocialClasses.Remove("other");
        foreach (ISessionItemScriptHost candidate in new ISessionItemScriptHost[] { host, new WorldlessHost(new Host(SocialRead)) })
        {
            using var owner = Owner();
            var before = owner.Version;
            var refused = owner.PickUpItem(before, "oid:tome", Accept, candidate);
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
            Assert.IsNull(Art(owner, "case"));
        }
    }

    // ARC-SCRIPT-2377 (IV46, SQ11): grant fate point raises the hero's points by one a request, in the move's own revision; an item or any other non-PC object changes nothing, and at 100 the grant is lost (FT7).
    [TestMethod]
    public void Grant_fate_point_raises_the_heros_points_in_the_moves_revision_and_the_save_keeps_them()
    {
        using var owner = Owner();
        var points = owner.QueryHeroFate()!.Value.Points;
        var before = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(GrantFate)).Disposition);
        Assert.AreEqual((points + 1, before + 1), (owner.QueryHeroFate()!.Value.Points, owner.Version.Revision));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(points + 1, restored.QueryHeroFate()!.Value.Points);

        using var twice = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, twice.PickUpItem(twice.Version, "oid:tome", Accept, new Host(GrantFateTwice)).Disposition);
        Assert.AreEqual(points + 2, twice.QueryHeroFate()!.Value.Points);

        using var item = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, item.PickUpItem(item.Version, "oid:tome", Accept, new Host(GrantFateItem)).Disposition);
        Assert.AreEqual(points, item.QueryHeroFate()!.Value.Points, "an item is no PC");
    }

    [TestMethod]
    public void A_grant_at_the_top_is_lost_and_the_session_keeps_100()
    {
        using var owner = Owner();
        while (owner.QueryHeroFate()!.Value.Points < 100) Assert.AreEqual(GameSessionDisposition.Changed, owner.GrantHeroFatePoint(owner.Version).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(GrantFate)).Disposition);
        Assert.AreEqual(100, owner.QueryHeroFate()!.Value.Points);
    }


    // A script that answers skip default after a draw or a fate point: the declined move still keeps what the run did, in its one revision.
    [TestMethod]
    public void A_script_that_answers_skip_default_keeps_its_draw_and_its_fate_point()
    {
        using var owner = Owner();
        var at = owner.QueryRandom();
        var result = owner.PickUpItem(owner.Version, "oid:tome", Accept, new Host(DeclineAfterDraw));
        Assert.AreEqual((GameSessionDisposition.Changed, at.Draws + 1), (result.Disposition, owner.QueryRandom().Draws));

        using var fate = Owner();
        var points = fate.QueryHeroFate()!.Value.Points;
        var declined = fate.PickUpItem(fate.Version, "oid:tome", Accept, new Host(DeclineAfterFate));
        Assert.AreEqual((GameSessionDisposition.Changed, points + 1), (declined.Disposition, fate.QueryHeroFate()!.Value.Points));
    }

    [TestMethod]
    public void The_random_social_class_origin_and_fate_commands_are_in_the_item_set_and_the_faction_and_armor_getters_stay_out()
    {
        var set = SessionItemScripts.OwnAdmission;
        foreach (var action in new[] { ScrCatalogue.Action.Random, ScrCatalogue.Action.GetSocialClass, ScrCatalogue.Action.GetOrigin, ScrCatalogue.Action.GrantFatePoint })
            Assert.IsTrue(set.Actions.Contains(action), $"action {action}");
        Assert.IsFalse(set.Actions.Contains(ScrCatalogue.Action.GetFaction) || set.Actions.Contains(ScrCatalogue.Action.GetArmor));
    }

    // The same host with the world part hidden: the question is not answerable.
    private sealed class WorldlessHost(Host inner) : ISessionItemScriptHost
    {
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => inner.Script(number);
        public bool GlobalFlag(int index) => inner.GlobalFlag(index);
        public int StoryState() => inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => inner.IsPc(critter);
        public SessionPrintedLine PrintedLine(int script, int line) => inner.PrintedLine(script, line);
        public SessionEffectDefinition? EffectDefinition(int number) => null;
    }

    // ARC-SCRIPT-3893 (ledger TZ68): a world with the one answer the tests ask; every other question throws.
    private sealed class InvisibleWorld(bool invisible) : ScrDelegatingQueries
    {
        public int Asked { get; private set; }
        protected override IScrWorldService World => throw new InvalidOperationException("not asked");
        public override bool? IsInvisible(ScrObjectRef obj) { Asked++; return invisible; }
    }

    private static ScrProgram FlagIf(Clause condition) => Program(If(condition, C(ScrCatalogue.Action.ReturnRunDefault)), Do(C(ScrCatalogue.Action.ReturnSkipDefault)));

    private static Host WorldHost(ScrProgram program, IScrWorldService? service, ScrProgram? get = null)
    {
        var host = new Host(HandedUp) { Service = service, GetScript = get is null ? null : HandedUp + 1, Critters = [SessionEventKinds.PlayerEntity] };
        host.Programs[HandedUp] = program;
        if (get is not null) host.Programs[HandedUp + 1] = get;
        return host;
    }

    [TestMethod]
    public void With_a_world_service_the_whole_interpreter_set_is_admitted_and_it_answers_what_the_session_does_not()
    {
        var program = FlagIf(C(ScrCatalogue.Condition.IsInvisible, (Triggerer, 0)));
        using var owner = Owner();
        var world = new InvisibleWorld(true);
        var passed = owner.PickUpItem(owner.Version, "oid:tome", Accept, WorldHost(program, world));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 1), (passed.Disposition, passed.Failure, world.Asked));

        // ARC-SCRIPT-3527: without a world service the condition is outside the host's set: its line fails alone and the move goes on.
        using var without = Owner();
        var skipped = without.PickUpItem(without.Version, "oid:tome", Accept, WorldHost(program, null));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, ScrCatalogue.Condition.IsInvisible),
            (skipped.Disposition, skipped.Failure, skipped.InsertScript!.LineFailures.Single().Refusal.Type));
    }

    [TestMethod]
    public void The_current_hour_is_the_sessions_own_answer_with_and_without_a_world_service()
    {
        var program = Program(Do(C(ScrCatalogue.Action.GetCurrentHour, (LocalVariable, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        foreach (var service in new IScrWorldService?[] { null, new InvisibleWorld(false) })
        {
            using var owner = Owner();
            var picked = owner.PickUpItem(owner.Version, "oid:tome", Accept, WorldHost(program, service));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (picked.Disposition, picked.Failure));
        }
    }

    [TestMethod]
    public void An_effect_or_a_question_a_move_cannot_serve_refuses_it_whole()
    {
        var refusals = new[]
        {
            Program(Do(C(ScrCatalogue.Action.FloatLine, N(1), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            Program(Do(C(ScrCatalogue.Action.UnfogTownMap, N(1))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            Program(Do(C(ScrCatalogue.Action.QueueSlide, N(1))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            Program(Do(C(ScrCatalogue.Action.TransformObject, N(5000))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            Program(Do(C(ScrCatalogue.Action.StopScriptEyeCandy, N(1), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            Program(Do(C(ScrCatalogue.Action.FloatNewspaperHeadline, N(0), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            FlagIf(C(ScrCatalogue.Condition.IsWieldingItem, (Triggerer, 0), N(1))),
            Program(Do(C(ScrCatalogue.Action.LoopFor, ((byte)ScrFocusKind.EveryPortalInVicinity, 0))), Do(C(ScrCatalogue.Action.LoopEnd)), Do(C(ScrCatalogue.Action.ReturnRunDefault))),
            FlagIf(C(ScrCatalogue.Condition.HasItemNamed, (Triggerer, 0), N(1))),
        };
        foreach (var (program, index) in refusals.Select((program, index) => (program, index)))
        {
            using var owner = Owner();
            var before = owner.Version;
            var refused = owner.PickUpItem(before, "oid:tome", Accept, WorldHost(program, new InvisibleWorld(false)));
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version), $"program {index}");
        }
    }

    [TestMethod]
    public void A_world_question_after_an_earlier_runs_effects_refuses_the_move()
    {
        var ask = FlagIf(C(ScrCatalogue.Condition.IsInvisible, (Triggerer, 0)));
        var effect = Program(Do(C(ScrCatalogue.Action.SetRumor, N(RumorNumber), (Triggerer, 0))), Do(C(ScrCatalogue.Action.ReturnRunDefault)));
        using var owner = Owner(scriptPoints: [SessionScriptPoint.Get, SessionScriptPoint.InsertItem]);
        var before = owner.Version;
        var refused = owner.PickUpItem(before, "oid:tome", Accept, WorldHost(ask, new InvisibleWorld(true), effect));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported, before), (refused.Disposition, refused.Failure, owner.Version));
    }
}
