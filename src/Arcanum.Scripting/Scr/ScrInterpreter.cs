using Arcanum.Data.Scripts;

namespace Arcanum.Scripting.Scr;

/// <summary>
/// One run of an admitted program (ARC-RES-042 E7–E11): fresh local variables, the attachment's local flags and
/// counters in a private copy, a line loop with the original's budget, and every global change kept in an overlay that
/// the run itself reads back and the result hands to the caller. It supports exactly the commands of
/// <see cref="ScrAdmissionSet.S43"/>.
/// </summary>
internal sealed class ScrInterpreter
{
    private readonly ScrProgram _program;
    private readonly int _number;
    private readonly ScrSlot _slot;
    private readonly uint _ownFileFlags;
    private readonly IScrHost _host;
    // OV2: assign object can write the run's triggerer, attachee and extra object, so the roles are the run's own copy.
    private ScrDispatcher.ScrRoles _roles;
    // OV2: the run's ten object variables (focus kind 11), empty at the start of every run.
    private readonly ScrObjectRef?[] _objects = new ScrObjectRef?[ScrCatalogue.LocalSlots];
    // The effects and the global overlay of one dispatch; a called script (OV1) adds to its caller's, as the original's
    // called run changes the same game.
    private sealed class Shared
    {
        public ScrDialogStart? Dialog;
        // ARC-SCRIPT-4217: the line behind each collected request, and how far each growing list has been noted.
        public readonly Dictionary<object, ScrRequestOrigin> Origins = new();
        public int NotedStates, NotedEffects, NotedCreations, NotedWorld, NotedSkillUses, NotedTeleports, NotedLines, NotedSlides, NotedFloats;
        // ARC-SCRIPT-2440: the transforms (40) of the dispatch so far, which number the placeholders of the objects they make.
        public int Transforms;
        // ARC-SCRIPT-3658: the basic prototype of the object each placeholder stands for.
        public readonly Dictionary<ScrObjectRef, int> Made = new();
        public readonly List<ScrCallRequest> Calls = new();
        public readonly List<ScrPrintLine> Lines = new();
        public readonly List<ScrSound> Sounds = new();
        public readonly List<ScrTeleport> Teleports = new();
        public readonly List<ScrSchemeRequest> Schemes = new();
        public readonly List<ScrSchematicRequest> Schematics = new();
        public readonly List<ScrReadingRequest> Readings = new();
        public readonly List<ScrSkillUse> SkillUses = new();
        public readonly List<ScrStateRequest> States = new();
        public readonly List<ScrEffectRequest> EffectChanges = new();
        public readonly List<ScrEyeCandy> EyeCandies = new();
        // ARC-WORLD-081: the create-object requests (PG1).
        public readonly List<ScrCreateRequest> Creations = new();
        // ARC-WORLD-114: the toggle-state and kill requests (SU6, PM1).
        public readonly List<ScrObjectStateRequest> ObjectStates = new();
        // ARC-SCRIPT-049: the objects the dispatch's toggle states left flipped (odd count) and the ones it killed, which its later dead and
        // switched-off tests read (the original flips the flag and kills at once).
        public readonly HashSet<ScrObjectRef> Toggled = new(), Killed = new();
        // ARC-SCRIPT-1661 (CP12): the (object, stat) pairs the dispatch's adjust stats wrote, which a later get stat of the same pair cannot read (the original writes at once; the host applies after the run), so that line fails.
        public readonly HashSet<(ScrObjectRef Object, int Stat)> AdjustedStats = new();
        // ARC-SCRIPT-1163 (NS1): the objects the dispatch's critter disbands let go, which its later following tests read (the original removes the leader at once).
        public readonly HashSet<ScrObjectRef> Disbanded = new();
        // ARC-SCRIPT-1899 (0x45DE90, 0x45DFC0): the dispatch's own make follows and disbands in order (a disband is a null leader), which its later following tests read: the original joins and leaves inline, the host applies after the run.
        public readonly List<(ScrObjectRef Follower, ScrObjectRef? Leader)> InlineLeaders = new();
        // ARC-SCRIPT-1772 (CQ4, CQ5): the objects the dispatch's toggle invulnerability left flipped (odd count), which its later invulnerable tests read; the objects whose faction a set faction wrote, which a later get faction cannot read (the host applies after the run), so that
        // line fails; and the name numbers its renames wrote, which a later is-named test of the same object reads (the original writes the field at once). A rename the host cannot apply refuses the whole run, so the read is only ever of an NPC.
        public readonly HashSet<ScrObjectRef> InvulnerabilityToggled = new(), FactionSet = new();
        public readonly Dictionary<ScrObjectRef, int> Names = new();
        // ARC-SCRIPT-1164 (E5-b): the sector and generator toggles of the dispatch, which its later conditions and toggles read back (the original writes the tables at once), the open states its open toggles left, and the requests themselves.
        public readonly Dictionary<(int X, int Y), bool> SectorBlocked = new();
        public readonly Dictionary<int, bool> GeneratorBlocked = new();
        public readonly Dictionary<ScrObjectRef, bool> OpenStates = new();
        public readonly List<ScrWorldRequest> WorldChanges = new();
        // ARC-SCRIPT-050: the float lines (FL4).
        public readonly List<ScrFloatLine> Floats = new();
        // ARC-DEV-205: the town maps unfog town map asked to reveal (UF1).
        public readonly List<int> TownMaps = new();
        // ARC-MAGIC-041: the use ammunition units requests (TI8).
        public readonly List<ScrAmmoUse> AmmoUses = new();
        // ARC-SCRIPT-1241: the fade actions (103), in action order.
        public readonly List<ScrFade> Fades = new();
        // ARC-RENDER-1171: the queue slide and end game requests (131, 132), in action order.
        public readonly List<ScrSlideRequest> Slides = new();
        // ARC-SCRIPT-1764: the queue newspaper and float newspaper headline requests (85, 86), in action order.
        public readonly List<ScrNewspaperRequest> Newspapers = new();
        // ARC-SCRIPT-042: the slots call-ex runs changed, in order, and the latest of each, which a later call-ex run of the same slot reads.
        public readonly List<ScrWriteback> SlotWrites = new();
        public readonly Dictionary<(ScrObjectRef, int), ScrSlot> Slots = new();
        public readonly SortedDictionary<int, bool> Flags = new();
        // ARC-DEV-100 (GV1–GV4): the run's writes to the global variables and to the PCs' variables and flags (the flags already spread over
        // their 32-flag word), read back by the run itself and handed to the caller with the global flags. ARC-DEV-265: a PC cell is keyed by
        // its PC, so two PCs keep apart arrays (fields 272 and 273 of each PC object, SA14).
        public readonly SortedDictionary<int, int> GlobalVariables = new();
        public readonly SortedDictionary<(ScrObjectRef Pc, int Index), int> PcVariables = new(ScrPcOrder.Instance);
        public readonly SortedDictionary<(ScrObjectRef Pc, int Index), bool> PcFlags = new(ScrPcOrder.Instance);
        public int? Story, StoryBefore;
        // ARC-SCRIPT-1165 (E5-c): what the dispatch's own story actions changed, which its later conditions read back (the original changes the game at once): the global
        // quest states it wrote, the rumors it quelled, and the blessings and curses of a PC it added (true) or removed (false), keyed by the object, the kind (true = curse) and the number.
        public readonly Dictionary<int, int> GlobalQuests = new();
        public readonly HashSet<int> Quelled = new(), Learned = new();
        public readonly Dictionary<(ScrObjectRef Object, bool Curse, int Number), bool> Blessings = new();
        // ARC-SCRIPT-4067 (MSC9): what the dispatch's own adjust gold requests changed of a PC's gold, which its later conditions and requests read back.
        public readonly Dictionary<ScrObjectRef, long> GoldChanges = new();
        // Lines executed by every run of the dispatch (a project bound across nested calls).
        public int Executed;
        // ARC-SCRIPT-3527: the failed clauses of the dispatch, each once.
        public readonly List<ScrLineFailure> Failures = new();
        public readonly HashSet<(int Script, int Line, ScrClauseSide Side)> Failed = new();
    }

    private readonly Shared _shared;
    private readonly int _depth;
    // ARC-SCRIPT-046: the attachment point of the run (its event's; a called script runs at its caller's, 0x44B030), which the dialog
    // action of a called script stores its flags and counters at.
    private readonly int _point;
    private ScrDialogStart? _dialog { get => _shared.Dialog; set => _shared.Dialog = value; }
    private List<ScrCallRequest> _calls => _shared.Calls;
    private List<ScrPrintLine> _lines => _shared.Lines;
    private List<ScrSound> _sounds => _shared.Sounds;
    private List<ScrTeleport> _teleports => _shared.Teleports;
    private List<ScrSchemeRequest> _schemes => _shared.Schemes;
    private List<ScrSchematicRequest> _schematics => _shared.Schematics;
    private List<ScrReadingRequest> _readings => _shared.Readings;
    private List<ScrSkillUse> _skillUses => _shared.SkillUses;
    private List<ScrStateRequest> _states => _shared.States;
    private SortedDictionary<int, bool> _flags => _shared.Flags;
    private int? _story { get => _shared.Story; set => _shared.Story = value; }
    private int? _storyBefore { get => _shared.StoryBefore; set => _shared.StoryBefore = value; }
    private readonly ScrRunOptions _options;
    // The line being executed, which an operand read that stops the run (an absent object of a PC operand) names.
    private int _line;
    // The side of the action being executed, and whether it was recorded as failed while it still returned a step.
    private ScrClauseSide _side;
    private bool _actionFailed;
    private readonly int[] _locals = new int[ScrCatalogue.LocalSlots];
    private readonly List<ScrTraceStep> _trace = new();
    private uint _localFlags, _counters;
    // The original's "no change" sentinel for remove/change this script.
    private int _changedNumber = -1;
    // PG7: the run's loop: the list loop for filled (null while no loop runs), the index of the current object, the line after the loop
    // for, and the current looped object (focus kind 10), which a finished loop leaves as it was.
    private IReadOnlyList<ScrObjectRef>? _loop;
    private int _loopIndex, _loopReturn;
    private ScrObjectRef? _looped;

    internal ScrInterpreter(ScrProgram program, int number, ScrSlot slot, uint ownFileFlags, ScrDispatcher.ScrRoles roles, IScrHost host, ScrRunOptions options,
        int point)
        : this(program, number, slot, ownFileFlags, roles, host, options, new Shared(), 0, point) { }

    private ScrInterpreter(ScrProgram program, int number, ScrSlot slot, uint ownFileFlags, ScrDispatcher.ScrRoles roles, IScrHost host, ScrRunOptions options,
        Shared shared, int depth, int point)
    {
        _program = program; _number = number; _slot = slot; _ownFileFlags = ownFileFlags; _roles = roles; _host = host; _options = options;
        _localFlags = slot.LocalFlags; _counters = slot.Counters; _shared = shared; _depth = depth; _point = point;
    }

    private class IndexStop(int line) : Exception { internal int Line { get; } = line; }
    private sealed class MissingObjectStop(int line) : IndexStop(line);
    // ARC-SCRIPT-3527: a case the interpreter does not model, found before the action changed anything: its line fails alone.
    private sealed class LineFailedStop(int type) : Exception
    {
        internal int Type { get; } = type;
    }
    // ARC-SCRIPT-4058: a question the host leaves unanswered, asked before the clause emitted anything: its line fails alone, as the original's actions go on to
    // the next line on their own failures (SLL3). A callee's line is caught by the callee's own run loop.
    private sealed class UnansweredStop : Exception;
    // An unreadable callee, a point outside the script array or a nesting deeper than the bound ends the whole dispatch.
    private sealed class CallRefusedStop(ScrStop stop) : Exception
    {
        internal ScrStop Stop { get; } = stop;
    }

    private enum Step { Next, Jump, ReturnSkip, ReturnRun, ReturnRunKept, Dialog }

    internal ScrDispatcher.Run Run(int line)
    {
        var lines = _program.Lines;
        var count = lines.Count;
        ScrStop stop = ScrStop.Budget; int? stopLine = null;
        try
        {
            var executed = 0;
            while (true)
            {
                if (executed == _options.MaxExecutedLines) { stop = ScrStop.Budget; stopLine = line; break; }
                // The original's line read compares unsigned, so any line outside 0..count−1 fails it.
                if (line < 0 || line >= count) { stop = ScrStop.LineOutOfRange; stopLine = line; break; }
                _line = line;
                var row = lines[line];
                var always = row.Condition.Type == ScrCatalogue.Condition.True;
                var held = false; var failed = false;
                var action = row.OnTrue; var step = Step.Next; var target = 0;
                // ARC-SCRIPT-3527: a clause outside the admitted set fails its line alone; a refused condition runs neither action (E13).
                if (!Admits(row, ScrClauseSide.Condition, row.Condition)) failed = true;
                else
                {
                    try { held = always || Condition(row.Condition, line); }
                    catch (UnansweredStop) { Unanswered(line, ScrClauseSide.Condition, row.Condition.Type); failed = true; }
                    if (!failed)
                    {
                        action = held ? row.OnTrue : row.OnFalse;
                        var side = _side = held ? ScrClauseSide.OnTrue : ScrClauseSide.OnFalse;
                        _actionFailed = false;
                        if (!Admits(row, side, action)) failed = true;
                        else
                            try { (step, target) = action.Type is ScrCatalogue.Action.CallScript or ScrCatalogue.Action.CallScriptEx ? CallAction(action, line) : Action(action, line); failed = _actionFailed; }
                            catch (LineFailedStop f) { Fail(new(line, side, ScrRefusalCode.ActionNotAdmitted, f.Type)); failed = true; }
                            catch (UnansweredStop) { Unanswered(line, side, action.Type); failed = true; }
                    }
                }
                // A loop for the run cannot fill goes on as one over an empty list (PG7): its body must not act without a loop, or on an earlier loop's
                // object. While a loop runs the original ignores a loop for, so such a line just goes on.
                if (failed && action.Type == ScrCatalogue.Action.LoopFor && _loop is null) { step = Step.Jump; target = ScrAdmission.AfterLoopEnd(_program, line); }
                NoteOrigins(line, action.Type);
                executed++;
                // The original bounds each run, not a chain of calls; the project bounds the dispatch as well.
                if (++_shared.Executed > _options.MaxCallDepth * _options.MaxExecutedLines) throw new CallRefusedStop(ScrStop.CallDepth);
                if (step == Step.Next)
                {
                    if (line < count - 1) { _trace.Add(new(line, row.Condition.Type, held, action.Type, line + 1, failed)); line++; continue; }
                    _trace.Add(new(line, row.Condition.Type, held, action.Type, null, failed));
                    stop = ScrStop.FellOffEnd; stopLine = line; break;
                }
                if (step == Step.Jump) { _trace.Add(new(line, row.Condition.Type, held, action.Type, target, failed)); line = target; continue; }
                _trace.Add(new(line, row.Condition.Type, held, action.Type, null, failed));
                stop = step switch { Step.ReturnRun => ScrStop.ReturnRunDefault, Step.ReturnRunKept => ScrStop.GotoRunDefaultKept, Step.Dialog => ScrStop.Dialog, _ => ScrStop.ReturnSkipDefault }; stopLine = line;
                break;
            }
        }
        catch (MissingObjectStop s) { stop = ScrStop.MissingObject; stopLine = s.Line; }
        catch (IndexStop s) { stop = ScrStop.IndexOutOfRange; stopLine = s.Line; }
        catch (CallRefusedStop s) when (_depth == 0)
        {
            // Nothing of the dispatch applies: an unreadable callee, a bad call-ex point or a too deep nesting ends it.
            // ARC-SCRIPT-4377: the slot the run had reached still goes to the host (ScrRunResult.StoppedSlot), which stores it when lines of the run applied at their lines.
            return new(new(ScrOutcome.SkipDefault, s.Stop, _number, null, Array.AsReadOnly(_trace.ToArray()), ScrEffects.None) { LineFailures = Failures() },
                new ScrSlot(_changedNumber != -1 ? _changedNumber : _slot.Script, _localFlags, _counters));
        }

        return Finish(stop, stopLine);
    }

    // ARC-SCRIPT-4475: the result of a finished run is built apart from Run, so the frame a nested run keeps on the stack stays small.
    private ScrDispatcher.Run Finish(ScrStop stop, int? stopLine)
    {
        var number = _slot.Script;
        // A return, or running past the last line, clears an auto-removing script (E8); a budget, a bad line or a
        // project bound does not (E9).
        if (stop is ScrStop.ReturnSkipDefault or ScrStop.ReturnRunDefault or ScrStop.FellOffEnd or ScrStop.Dialog && (_ownFileFlags & ScrCatalogue.FileFlag.AutoRemoving) != 0) number = 0;
        // Remove or change this script takes effect after the run, over the auto-removal (E10).
        if (_changedNumber != -1) number = _changedNumber;
        var outcome = stop is ScrStop.ReturnRunDefault or ScrStop.GotoRunDefaultKept ? ScrOutcome.RunDefault : ScrOutcome.SkipDefault;
        var flags = _flags.Where(p => p.Value != _host.GlobalFlag(p.Key)).Select(p => new ScrFlagWrite(p.Key, p.Value)).ToArray();
        int? story = _story is { } s2 && s2 != _storyBefore ? s2 : null;
        var stores = StoreWrites();
        var result = new ScrRunResult(outcome, stop, _number, stopLine, Array.AsReadOnly(_trace.ToArray()), ScrEffects.None) { LineFailures = Failures() };
        return new(result, new ScrSlot(number, _localFlags, _counters), flags, story, _dialog, _calls.Count == 0 ? null : Array.AsReadOnly(_calls.ToArray()),
            _lines.Count == 0 ? null : Array.AsReadOnly(_lines.ToArray()), _sounds.Count == 0 ? null : Array.AsReadOnly(_sounds.ToArray()),
            _teleports.Count == 0 ? null : Array.AsReadOnly(_teleports.ToArray()), _schemes.Count == 0 ? null : Array.AsReadOnly(_schemes.ToArray()),
            _schematics.Count == 0 ? null : Array.AsReadOnly(_schematics.ToArray()),
            _readings.Count == 0 ? null : Array.AsReadOnly(_readings.ToArray()),
            _skillUses.Count == 0 ? null : Array.AsReadOnly(_skillUses.ToArray()),
            _states.Count == 0 ? null : Array.AsReadOnly(_states.ToArray()),
            _shared.EffectChanges.Count == 0 ? null : Array.AsReadOnly(_shared.EffectChanges.ToArray()),
            _shared.EyeCandies.Count == 0 ? null : Array.AsReadOnly(_shared.EyeCandies.ToArray()),
            _shared.SlotWrites.Count == 0 ? null : Array.AsReadOnly(_shared.SlotWrites.ToArray()),
            _shared.Creations.Count == 0 ? null : Array.AsReadOnly(_shared.Creations.ToArray()),
            _shared.ObjectStates.Count == 0 ? null : Array.AsReadOnly(_shared.ObjectStates.ToArray()),
            _shared.Floats.Count == 0 ? null : Array.AsReadOnly(_shared.Floats.ToArray()), stores,
            _shared.TownMaps.Count == 0 ? null : Array.AsReadOnly(_shared.TownMaps.ToArray()),
            _shared.AmmoUses.Count == 0 ? null : Array.AsReadOnly(_shared.AmmoUses.ToArray()),
            _shared.Fades.Count == 0 ? null : Array.AsReadOnly(_shared.Fades.ToArray()),
            _shared.WorldChanges.Count == 0 ? null : Array.AsReadOnly(_shared.WorldChanges.ToArray()),
            _shared.Slides.Count == 0 ? null : Array.AsReadOnly(_shared.Slides.ToArray()),
            _shared.Newspapers.Count == 0 ? null : Array.AsReadOnly(_shared.Newspapers.ToArray()))
            { Origins = _shared.Origins.Count == 0 ? null : _shared.Origins };
    }

    // ARC-SCRIPT-4217: the requests the line's action added are this line's. A called script notes its own first, so its caller's line finds none left.
    private void NoteOrigins(int line, int action)
    {
        var origin = new ScrRequestOrigin(_number, line, action);
        void Note<T>(List<T> requests, ref int noted) where T : notnull
        {
            for (var i = noted; i < requests.Count; i++) _shared.Origins.TryAdd(requests[i], origin);
            noted = requests.Count;
        }
        Note(_shared.ObjectStates, ref _shared.NotedStates);
        Note(_shared.EffectChanges, ref _shared.NotedEffects);
        Note(_shared.Creations, ref _shared.NotedCreations);
        Note(_shared.WorldChanges, ref _shared.NotedWorld);
        Note(_shared.SkillUses, ref _shared.NotedSkillUses);
        Note(_shared.Teleports, ref _shared.NotedTeleports);
        Note(_shared.Lines, ref _shared.NotedLines);
        Note(_shared.Slides, ref _shared.NotedSlides);
        Note(_shared.Floats, ref _shared.NotedFloats);
        // A slot write is replaced in place by a later one of the same object and point, so the list is read whole.
        foreach (var write in _shared.SlotWrites) _shared.Origins.TryAdd(write, origin);
    }

    private bool Condition(ScrClause c, int line) => c.Type switch
    {
        ScrCatalogue.Condition.LocalFlag => ((_localFlags >> LocalFlag(Get(c, 0), line)) & 1) != 0,
        ScrCatalogue.Condition.Equal => Get(c, 0) == Get(c, 1),
        ScrCatalogue.Condition.LessOrEqual => Get(c, 0) <= Get(c, 1),
        ScrCatalogue.Condition.GlobalFlag => Flag(GlobalFlag(Get(c, 0), line)),
        // Following: the first object's leader is the second object (both single objects in the set).
        ScrCatalogue.Condition.FollowingPc => FollowsObject(Object(c, 0, line), Object(c, 1, line)),
        ScrCatalogue.Condition.Jilted => _host.IsJilted(Object(c, 0, line)),
        // MSC9–MSC11 (0x4451B0 cases 2, 0x17, 0x34): list conditions over operand 0; has gold passes a member whose gold is at least operand 1 (signed, read once).
        ScrCatalogue.Condition.HasGold => HasGoldHolds(c, line),
        ScrCatalogue.Condition.HasMaxFollowers => ListHolds(c, obj => GoldFollowers.HasMaxFollowers(obj) ?? throw new MissingObjectStop(line)),
        ScrCatalogue.Condition.IsWaitingForLeader => ListHolds(c, obj => GoldFollowers.IsWaitingForLeader(obj) ?? throw new MissingObjectStop(line)),
        // GF9, FK5 (SG1–SG6): a guard condition on a group or follower focus kind tests each object of the list by the list rule (kind 13 every one, kind 14 one is enough).
        ScrCatalogue.Condition.PcQuestState or ScrCatalogue.Condition.HasItemNamed or ScrCatalogue.Condition.IsNamed or ScrCatalogue.Condition.IsWieldingItem or ScrCatalogue.Condition.HasReputation
            when (ScrFocusKind)c.Kind(0) is ScrFocusKind.EveryoneInGroup or ScrFocusKind.AnyoneInGroup or ScrFocusKind.EveryFollower or ScrFocusKind.AnyFollower => ListHolds(c, obj => GuardHolds(c, obj)),
        // SG1: the guard conditions, one object each; the quest state's second value is its third operand.
        ScrCatalogue.Condition.PcQuestState => ScrGuards.Holds(c.Type, Object(c, 0, line), Get(c, 1), Get(c, 2), Queries),
        // ARC-SCRIPT-1772 (CQ5): an object the run renamed answers its new name number (the guard's mind-control test stays the host's).
        ScrCatalogue.Condition.IsNamed when _shared.Names.Count > 0 && Object(c, 0, line) is var named && _shared.Names.TryGetValue(named, out var renamed) => !Queries.IsMindControlled(named) && renamed == Get(c, 1),
        ScrCatalogue.Condition.HasItemNamed or ScrCatalogue.Condition.IsNamed or ScrCatalogue.Condition.IsWieldingItem or ScrCatalogue.Condition.HasReputation
            => ScrGuards.Holds(c.Type, Object(c, 0, line), Get(c, 1), 0, Queries),
        // CP9 (0x4451B0 case 0x25): the objects of the operand that are NPCs with the animal critter flag; the list rule of the other object tests.
        ScrCatalogue.Condition.IsAnimal => ListHolds(c, obj => Critters.IsAnimal(obj) ?? throw new MissingObjectStop(line)),
        // CP11 (0x4451B0 case 0x1f): the objects of operand 0 that are a PC or an NPC with the combat-mode bit (0x4B3D50); the same list rule.
        ScrCatalogue.Condition.IsInCombat => ListHolds(c, obj => Critters.IsInCombat(obj) ?? throw new MissingObjectStop(line)),
        // CS1–CS9 (ARC-SCRIPT-1733; 0x4451B0 cases 10, 15, 25, 26, 28, 29, 30, 38, 51): the single-object field and record reads follow the list rule of the other object tests; met before, can see and can hear take the first object of each of two operands
        // (0x44B960) and stop the run when either is absent, as the other two-object conditions here do.
        ScrCatalogue.Condition.MetPcBefore => CritterStates.MetPcBefore(Object(c, 0, line), Object(c, 1, line)) ?? throw new MissingObjectStop(line),
        ScrCatalogue.Condition.CanSeeObject => CritterStates.CanSee(Object(c, 0, line), Object(c, 1, line)) ?? throw new MissingObjectStop(line),
        ScrCatalogue.Condition.CanHearObject => CritterStates.CanHear(Object(c, 0, line), Object(c, 1, line)) ?? throw new MissingObjectStop(line),
        ScrCatalogue.Condition.IsInvisible => ListHolds(c, obj => CritterStates.IsInvisible(obj) ?? throw new MissingObjectStop(line)),
        ScrCatalogue.Condition.IsSurrendered => ListHolds(c, obj => CritterStates.IsSurrendered(obj) ?? throw new MissingObjectStop(line)),
        ScrCatalogue.Condition.IsInDialog => ListHolds(c, obj => CritterStates.IsInDialog(obj) ?? throw new MissingObjectStop(line)),
        ScrCatalogue.Condition.IsInvulnerable => ListHolds(c, obj => _shared.InvulnerabilityToggled.Contains(obj) != (CritterStates.IsInvulnerable(obj) ?? throw new MissingObjectStop(line))),
        ScrCatalogue.Condition.IsUndead => ListHolds(c, obj => CritterStates.IsUndead(obj) ?? throw new MissingObjectStop(line)),
        ScrCatalogue.Condition.IsProwling => ListHolds(c, obj => CritterStates.IsProwling(obj) ?? throw new MissingObjectStop(line)),
        // CS12–CS14 (ARC-SCRIPT-1771; 0x4451B0 cases 11, 19 and 34): bad associates and monster of type follow the list rule (the type is read once for the whole list; the original reads the list first, 0x44B4E0, then the value, 0x44BA70, which differs only if reading the value could stop the run); within range takes the first object of operand 0 and three values, and is true when the tile distance
        // of its location and the point (x operand 2, y operand 3) is at most the range of operand 1.
        ScrCatalogue.Condition.BadAssociates => ListHolds(c, obj => CritterStates.HasBadAssociates(obj) ?? throw new MissingObjectStop(line)),
        ScrCatalogue.Condition.MonsterOfType => MonsterOfTypeHolds(c, line),
        ScrCatalogue.Condition.WithinRange => WithinRange(c, line),
        // WE5: the identified count over the operand's objects; none identified is false and, for one object, all is true. An absent
        // object names none, so the condition fails (a focus kind that names several objects names no item, so each of them counts as not identified).
        ScrCatalogue.Condition.Identified => Objects(c, 0).Count(obj => Items.IsIdentified(obj) ?? throw new MissingObjectStop(line)) > 0,
        // WE6: the global the rewield (0x465530) sets around its runs.
        ScrCatalogue.Condition.ItemsBeingRewielded => Items.ItemsBeingRewielded(),
        // HW1, HW2: the dead test (0x45D8D0) and the "off" object flag over the operand's objects, true by the list rule of SG6; an object the
        // host does not know stops the run.
        ScrCatalogue.Condition.IsDead => ListHolds(c, obj => _shared.Killed.Contains(obj) || (States.IsDead(obj) ?? throw new MissingObjectStop(line))),
        ScrCatalogue.Condition.IsSwitchedOff => ListHolds(c, obj => _shared.Toggled.Contains(obj) != (States.IsSwitchedOff(obj) ?? throw new MissingObjectStop(line))),
        // SC1: the four body bits (0x3C) of the spell flags (case 0x4458D5, field 0x14 through 0x406CA0), over the operand's objects by the list rule of SG6.
        ScrCatalogue.Condition.HasBodySpell => ListHolds(c, obj => ((Spells.SpellFlags(obj) ?? throw new MissingObjectStop(line)) & BodySpellFlags) != 0),
        // SC18 (ARC-SCRIPT-1734, 0x4451B0 cases 0xC, 0xD, 0x10): polymorphed (0x20000), shrunk (0x80000) and mirror image (0x40000), each a single bit of the same spell flags word (field 0x14, 0x406CA0), over the operand's objects by the list rule of SG6.
        ScrCatalogue.Condition.IsPolymorphed => ListHolds(c, obj => ((Spells.SpellFlags(obj) ?? throw new MissingObjectStop(line)) & PolymorphedSpellFlag) != 0),
        ScrCatalogue.Condition.IsShrunk => ListHolds(c, obj => ((Spells.SpellFlags(obj) ?? throw new MissingObjectStop(line)) & ShrunkSpellFlag) != 0),
        ScrCatalogue.Condition.HasMirrorImage => ListHolds(c, obj => ((Spells.SpellFlags(obj) ?? throw new MissingObjectStop(line)) & MirrorImageSpellFlag) != 0),
        // SC2: influenced by (0x459380) the spell of operand 1, SC3: knows (0x4B1950) the spell of operand 1, SC4: its mastered college (0x4B1CB0) equals operand 1 (−1 matches an object with no mastery, and any object that is not a PC or NPC).
        ScrCatalogue.Condition.InfluencedBySpell => SpellHolds(c, line, (obj, spell) => Spells.IsInfluencedBy(obj, spell)),
        ScrCatalogue.Condition.KnowsSpell => SpellHolds(c, line, (obj, spell) => Spells.KnowsSpell(obj, spell)),
        ScrCatalogue.Condition.MasteredSpellCollege => SpellHolds(c, line, (obj, college) => Spells.MasteredCollege(obj) is { } mastered ? mastered == college : null),
        // SQ1–SQ6 (ARC-SCRIPT-1165): daytime is the hour 6 to 17 (0x45ACF0, case 1 at 0x4451FD); global quest state compares the quest's game-wide state (0x4C51A0) with the value (case 7);
        // blessing and curse (cases 8 and 9: 0x4C4280, 0x4C3DD0) over the operand's objects by the list rule of SG6, value read once; rumor known (case 40: 0x4C58D0) of the first object;
        // rumor quelled (case 41: 0x4C5650).
        ScrCatalogue.Condition.Daytime => (Storyline.Time() ?? throw new UnansweredStop()).IsDay,
        ScrCatalogue.Condition.GlobalQuestState => GlobalQuest(Get(c, 0)) == Get(c, 1),
        ScrCatalogue.Condition.HasBlessing or ScrCatalogue.Condition.HasCurse => BlessingHolds(c, line),
        ScrCatalogue.Condition.RumorKnown => KnownRumor(c, line),
        ScrCatalogue.Condition.RumorQuelled => RumorQuelled(Get(c, 0)),
        // WO4, WO5, WO9 (ARC-SCRIPT-1164): obj is open (case 0x24: the first object's portal or container art frame is not 0; any other object and an absent one is false), sector is blocked (case 0x2D: the sector of the two numbers, y ORed with x's
        // sign word, is on the blocked list) and monster generator disabled (case 0x2E: bit 0x80 of the slot's table byte), each as the run's own toggles left it.
        ScrCatalogue.Condition.ObjIsOpen => OptionalObject(c, 0) is { } openable && IsOpenNow(openable, line),
        ScrCatalogue.Condition.SectorIsBlocked => SectorIsBlockedNow(Get(c, 0), Get(c, 1)),
        ScrCatalogue.Condition.MonsterGenDisabled => GeneratorIsBlockedNow(Get(c, 0)),
        _ => throw new InvalidOperationException("Condition outside the interpreter's set."),
    };

    private bool Admits(ScrLine row, ScrClauseSide side, ScrClause clause)
    {
        if (ScrAdmission.Check(row, side, clause, _options.Admission) is not { } refusal) return true;
        Fail(refusal);
        return false;
    }

    private void Unanswered(int line, ScrClauseSide side, int type) => Fail(new(line, side, ScrRefusalCode.QuestionUnanswered, type));

    private void Fail(ScrRefusal refusal)
    {
        if (_shared.Failed.Add((_number, refusal.Line, refusal.Side))) _shared.Failures.Add(new(_number, refusal));
    }

    private IReadOnlyList<ScrLineFailure> Failures() => _shared.Failures.Count == 0 ? Array.Empty<ScrLineFailure>() : Array.AsReadOnly(_shared.Failures.ToArray());

    /// <summary>
    /// ARC-SCRIPT-4475: the two actions that nest a run (call script, call script ex) stay out of <see cref="Action"/>, whose frame is the
    /// largest of the interpreter (its many cases give it tens of kilobytes of stack); a nested run then costs this small frame, the callee's
    /// <see cref="Run"/> and <see cref="Call"/>, so the call bound refuses long before the stack runs out. Same behaviour as when they were cases of it.
    /// </summary>
    private (Step, int) CallAction(ScrClause a, int line)
    {
        if (a.Type == ScrCatalogue.Action.CallScript)
        {
            // OV1: the script of operand 0 from the line of operand 1, with operand 2 the triggerer and operand 3 the attachee,
            // no extra object, the callee's own header flags and counters and fresh variables; nothing it changes about
            // itself is kept and its return code is ignored, so the caller goes on.
            Call(Get(a, 0), Get(a, 1), OptionalObject(a, 2), OptionalObject(a, 3));
        }
        else
        {
            // WE3: the object whose attachment runs (operand 0), the point and the line (values), and the triggerer (operand 3).
            CallEx(OptionalObject(a, 0), Get(a, 1), Get(a, 2), OptionalObject(a, 3), line);
        }
        return (Step.Next, 0);
    }

    [OriginalFunction(0x45D0C0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x44B9B0, OriginalFunctionScope.Partial)]
    private (Step, int) Action(ScrClause a, int line)
    {
        switch (a.Type)
        {
            case ScrCatalogue.Action.DoNothing: return (Step.Next, 0);
            case ScrCatalogue.Action.ReturnSkipDefault: return (Step.ReturnSkip, 0);
            case ScrCatalogue.Action.ReturnRunDefault: return (Step.ReturnRun, 0);
            // X6: the target is read like any number (computed or literal) and returned as the line's result, so -1..-4 are the control codes;
            // any other line outside the script ends the run when it is read (E9).
            case ScrCatalogue.Action.Goto:
                var jump = Get(a, 0);
                // ARC-SCRIPT-4083 (ledger LLT4): the installed jump of the Crash Site tile script lands one line before its run-to lines.
                if (!_options.Rules.CreatureRunTileNeverRuns && IsCreatureRunJump(jump)) jump++;
                return jump switch
                {
                    ScrGoto.NextLine => (Step.Next, 0),
                    ScrGoto.SkipDefault => (Step.ReturnSkip, 0),
                    ScrGoto.RunDefault => (Step.ReturnRun, 0),
                    ScrGoto.RunDefaultKept => (Step.ReturnRunKept, 0),
                    _ => (Step.Jump, jump),
                };
            case ScrCatalogue.Action.CallScriptIn:
            {
                // Script, line, triggerer, attachee, seconds; an absent role is stored as absent, as the original stores a
                // null handle (TE9: whether it still exists is decided when the call fires).
                var script = Get(a, 0); var at = Get(a, 1);
                var triggerer = OptionalObject(a, 2); var attachee = OptionalObject(a, 3);
                _calls.Add(new(ScrCallKind.Schedule, script, at, triggerer, attachee, CallDelay(Get(a, 4))));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.CallScriptAt:
            {
                // ARC-SCRIPT-2824 (TQ17, TE2; case 55 of 0x447220, one body with call in): the same operands and the same kind-4 Script event, but the delay is the time to the operand's
                // time of day (counted from the start hour) in game seconds, with no factor 8. The "now" is the clock the host answers; a host with none fails the line.
                var script = Get(a, 0); var at = Get(a, 1);
                var triggerer = OptionalObject(a, 2); var attachee = OptionalObject(a, 3);
                var time = (_host as IScrTimeQueries)?.Time() ?? throw new UnansweredStop();
                _calls.Add(new(ScrCallKind.Schedule, script, at, triggerer, attachee, CallAtDelay(Get(a, 4), time)));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.RemoveScriptCall:
                _calls.Add(new(ScrCallKind.Remove, Get(a, 0), 0, null, OptionalObject(a, 1), 0));
                return (Step.Next, 0);
            case ScrCatalogue.Action.Dialog:
            {
                // The conversation starts only for a PC triggerer; the action ends the run with skip default either way (0x447282).
                var node = Get(a, 0);
                if (_roles.Triggerer is { } pc && _host.IsPc(pc))
                {
                    // ARC-SCRIPT-046: a called script's dialog (its caller goes on) is one more conversation of the dispatch: a project
                    // limit starts no second one. ARC-SCRIPT-3527: the action is recorded as a failed line and still ends its run.
                    if (_depth > 0) StoreDialogSlot();
                    if (_dialog is not null) { Fail(new(line, _side, ScrRefusalCode.ActionNotAdmitted, ScrCatalogue.Action.Dialog)); _actionFailed = true; }
                    else _dialog = new(pc, _roles.Attachee, _number, line, node) { Point = _point };
                }
                return (Step.Dialog, 0);
            }
            case ScrCatalogue.Action.PrintLine:
            {
                // Ledger IS2: the DLG of the running attachment's script (the number this run executes, as for the dialog
                // action: 2188 during a mind-controlled run, E6), operand 0 the line, operand 1 a number shown with it;
                // without an attachee nothing is printed.
                var at = Get(a, 0); var kind = Get(a, 1);
                if (_roles.Attachee is not null) _lines.Add(new(_number, at, kind, _roles.Triggerer, _roles.Attachee));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.FloatLine: FloatLine(a); return (Step.Next, 0);
            case ScrCatalogue.Action.GetArea:
            {
                // GA1: the first object of operand 0, its area into operand 1. The original reads an empty list's uninitialised first slot; an
                // absent object stops the run (the project rule of the single-object commands). A host that cannot answer (GA3 not modelled)
                // fails the line.
                var obj = Object(a, 0, line);
                Set(a, 1, Areas.AreaOf(obj) ?? throw new UnansweredStop(), line);
                return (Step.Next, 0);
            }
            // SN28: play sound plays the effect once without a position; play sound on plays it once on the object's tile;
            // play sound scheme is the session's scheme request with the two ids as given.
            case ScrCatalogue.Action.PlaySound: _sounds.Add(new(ScrSoundKind.Effect, Get(a, 0))); return (Step.Next, 0);
            case ScrCatalogue.Action.PlaySoundOn:
            {
                // The original passes an absent object's null handle on to the sound call (undefined); nothing plays here.
                var id = Get(a, 0);
                if (OptionalObject(a, 1) is { } on) _sounds.Add(new(ScrSoundKind.OnObject, id, 0, on));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.PlaySoundScheme: _sounds.Add(new(ScrSoundKind.Scheme, Get(a, 0), Get(a, 1))); return (Step.Next, 0);
            case ScrCatalogue.Action.Teleport:
            {
                // TR1: the object, then the catalogue map, x and y as values; the run goes on. An absent object asks for
                // nothing here (the original would queue a teleport of no object; NOT_VERIFIED what its processing does).
                int[] values = [Get(a, 1), Get(a, 2), Get(a, 3)];
                if (OptionalObject(a, 0) is { } who) _teleports.Add(ScrGuards.Teleport(a.Type, who, values));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.FadeAndTeleport:
            {
                // TR2: seconds, sound and movie, the object, then the map, x and y.
                int[] values = [Get(a, 0), Get(a, 1), Get(a, 2), Get(a, 4), Get(a, 5), Get(a, 6)];
                if (OptionalObject(a, 3) is { } who) _teleports.Add(ScrGuards.Teleport(a.Type, who, values));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetAutoLevelScheme:
            {
                // OL30: the object operand is a list and every object in it gets the number (a value); the host writes it for a
                // PC or an NPC and ignores any other object (0x4A6D90). The set's focus kinds name one object each, and an absent
                // one names none (inference: the original's list would hold a null handle, which its setter refuses; not traced).
                // The run goes on.
                var scheme = Get(a, 1);
                foreach (var obj in Objects(a, 0)) _schemes.Add(new(obj, scheme));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ShowBook:
            case ScrCatalogue.Action.ShowPicture:
            case ScrCatalogue.Action.ShowPlaque:
            {
                // ARC-UI-049 (0x447220 cases 64, 65, 114): the number (a start line, or a picture's art) and the viewer object; an absent
                // viewer shows nothing (the original's open needs the local player). The run goes on.
                var number = Get(a, 0);
                var kind = a.Type switch
                {
                    ScrCatalogue.Action.ShowBook => ScrReadingKind.Book,
                    ScrCatalogue.Action.ShowPicture => ScrReadingKind.Picture,
                    _ => ScrReadingKind.Plaque,
                };
                if (OptionalObject(a, 1) is { } viewer) _readings.Add(new(kind, number, viewer));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.StartSchematicUi:
            {
                // SW8 (TC2, both fixed): the object operand; an absent object opens nothing (the original's null test). The host
                // resolves a PC or an NPC and its leader instead of the original's never-filled callback. The run goes on.
                if (OptionalObject(a, 0) is { } who) _schematics.Add(new(who));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetPcQuestState:
            {
                // SS2: the object operand 0 names, then the quest and the state; the run's attachee is the quest's giver.
                var quest = Get(a, 1); var state = Get(a, 2);
                foreach (var obj in Objects(a, 0)) AddQuestRequest(new(ScrStateKind.QuestState, obj, quest, state, _roles.Attachee));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.MarkMapLocation:
            case ScrCatalogue.Action.SetRumor:
            {
                // SS3, SS4: the number, then the first object operand 1 names; an absent one asks for nothing.
                var number = Get(a, 0);
                if (OptionalObject(a, 1) is { } obj)
                {
                    var request = new ScrStateRequest(a.Type == ScrCatalogue.Action.MarkMapLocation ? ScrStateKind.KnownArea : ScrStateKind.Rumor, obj, number);
                    if (!StateAppliedAtAction(request))
                    {
                        _states.Add(request);
                        // SQ3 (ARC-SCRIPT-1165): a rumor the PC learned in this run is known to the run's later rumor-known tests.
                        if (a.Type == ScrCatalogue.Action.SetRumor && _host.IsPc(obj)) _shared.Learned.Add(number);
                    }
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.UseAmmoUnits:
            {
                // TI8 (ARC-MAGIC-041; 0x44A9BA): operand 0 is the count, operand 1 the object; the original calls the unit use (0x4658E0) with the
                // object as the source, no destination, the count and the type 2 (the power cells). An absent object, or a count of 0, does nothing.
                // The project's reading: a negative count is asked for nothing either (the original would add units to the source; no installed
                // script has one).
                var count = Get(a, 0);
                if (OptionalObject(a, 1) is { } holder && count > 0) _shared.AmmoUses.Add(new(holder, count, PowerCellAmmoType));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.Fade:
            {
                // MV5 (ARC-SCRIPT-1241; 0x447220 case 0x67): four numbers, seconds, sound, movie and the flag that picks how the screen comes back.
                // The original fades out first, then reads seconds, sound and movie, jumps the clock and plays, and reads the flag last (operand reads have no side
                // effects, so reading all four here is the same); the host does the rest from the operands as read. The run goes on, as the original's does after the movie.
                var fade = new ScrFade(Get(a, 0), Get(a, 1), Get(a, 2), Get(a, 3));
                if (!FadedAtAction(fade)) _shared.Fades.Add(fade);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.QueueNewspaper:
                // NP9 (case 0x55 → 0x4BF140): the first number is the issue and the second the front flag, both as read (0x44BA70); the host applies the queue's rule (NQ3).
                _shared.Newspapers.Add(new(ScrNewspaperKind.Queue, Get(a, 0), Get(a, 1) != 0, null));
                return (Step.Next, 0);
            case ScrCatalogue.Action.FloatNewspaperHeadline:
                // NP10 (case 0x56, X9): the object is operand slot 1 (0x44B960: a group's first object); slot 0 is never read. The host reads the head issue's headline and floats it over the object; without an object nothing floats.
                if (OptionalObject(a, 1) is { } speaker) _shared.Newspapers.Add(new(ScrNewspaperKind.FloatHeadline, 0, false, speaker, _roles.Triggerer));
                return (Step.Next, 0);
            case ScrCatalogue.Action.QueueSlide:
                // SS3 (case 0x83, 0x460B80 → 0x569AA0): the operand's value is the slide number the show's queue takes; the host keeps the 100-slide bound.
                _shared.Slides.Add(new(ScrSlideKind.Queue, Get(a, 0)));
                return (Step.Next, 0);
            case ScrCatalogue.Action.EndGame:
                // SS4 (case 0x84, 0x460530 → 0x57CDE0): the end of the game is asked for and the run goes on (the interface acts 50 ms later); the multiplayer packet that follows in a network game is not modelled.
                _shared.Slides.Add(new(ScrSlideKind.EndGame, 0));
                return (Step.Next, 0);
            case ScrCatalogue.Action.UnfogTownMap:
            {
                // UF1 (ARC-DEV-205): operand 0 is the town map; the original reveals every cell of it (0x4BEAB0 → 0x4BED30) and does nothing for
                // town map 0. A negative number is asked for nothing either (the project's reading: no town map has one).
                var townMap = Get(a, 0);
                if (townMap > 0) _shared.TownMaps.Add(townMap);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.AddReputation:
            case ScrCatalogue.Action.RemoveReputation:
            {
                // SS5: every object operand 0 names, then the reputation.
                var reputation = Get(a, 1);
                foreach (var obj in Objects(a, 0))
                    CollectOrApplyState(new(a.Type == ScrCatalogue.Action.AddReputation ? ScrStateKind.AddReputation : ScrStateKind.RemoveReputation, obj, reputation));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.AssignObject:
            {
                // OV2: the first object operand 1 names (none for an absent one) goes into the store operand 0 names: the
                // triggerer, the attachee, the extra object or an object variable; any other focus kind is not written.
                var value = OptionalObject(a, 1);
                var index = a.Value(0);
                switch ((ScrFocusKind)a.Kind(0))
                {
                    case ScrFocusKind.Triggerer: _roles = _roles with { Triggerer = value }; break;
                    case ScrFocusKind.Attachee: _roles = _roles with { Attachee = value }; break;
                    case ScrFocusKind.ExtraObject: _roles = _roles with { Extra = value }; break;
                    case ScrFocusKind.LocalObject: _objects[index] = value; break;
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetObjectType:
            {
                // OV3: the object's type field into the number store operand 1 names; an absent object, or one the host does not
                // know, stops the run (the project rule of the single-object commands).
                var obj = Object(a, 0, line);
                var type = Queries.ObjectType(obj) ?? throw new MissingObjectStop(line);
                Set(a, 1, type, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetSkill:
            {
                // SX1, SX2: the skill number, the object, then the store; the effective level (basic below 12, tech index skill − 12
                // from 12); a number outside 0..15 stores 0, as the original's level functions return. The original reads an absent
                // object's null handle through the object pool (undefined); the run stops here as at every other object read.
                var skill = Get(a, 0);
                var who = Object(a, 1, line);
                Set(a, 2, skill is >= 0 and < SkillNumbers ? Skills.SkillLevel(who, skill) ?? throw new UnansweredStop() : 0, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetStat:
            {
                // GS1 (0x447BEE): the stat number, the object, then the store; the effective stat from the stat getter. GS2: intelligence (4)
                // above 4 reads 1 for a critter the dumb test (0x45FC00) accepts, which above 4 means a dumb background. The original reads an
                // absent object's null handle through the object pool (undefined); the run stops here as at every other object read. A host
                // that cannot answer (GS3) fails the line alone (ARC-SCRIPT-4058).
                var stat = Get(a, 0);
                var who = Object(a, 1, line);
                // ARC-SCRIPT-3974 (GS8): the damage bonus is derived from strength, so a pending adjustment of strength makes it stale too.
                if (_shared.AdjustedStats.Contains((who, stat)) || (stat == DamageBonusStat && _shared.AdjustedStats.Contains((who, StrengthStat))))
                    throw new UnansweredStop();
                var value = Stats.EffectiveStat(who, stat) ?? throw new UnansweredStop();
                if (stat == DumbStat && value > DumbStat && Stats.IsDumbByBackground(who)) value = 1;
                Set(a, 2, value, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.AdjustGold:
            {
                // MSC9 (0x447220 case 0x23): operand 0 an object, operand 1 signed. An amount of 0 does nothing; a loss takes effect only when the gold covers it (else nothing). A gain
                // and an object that is no PC are reached by no installed run (MSC13): the host does not model them and the line fails. An absent object does nothing (MSC9).
                if (OptionalObject(a, 0) is not { } who) return (Step.Next, 0);
                var amount = Get(a, 1);
                if (amount == 0) return (Step.Next, 0);
                if (!GoldFollowers.CanAdjustGold(who, amount)) throw new UnansweredStop();
                var held = GoldOf(who) ?? throw new UnansweredStop();
                if (held + amount >= 0)
                {
                    var request = new ScrStateRequest(ScrStateKind.AdjustGold, who, 0, amount);
                    if (!StateAppliedAtAction(request))
                    {
                        _states.Add(request);
                        _shared.GoldChanges[who] = _shared.GoldChanges.GetValueOrDefault(who) + amount;
                    }
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.AdjustStat:
            {
                // CP12 (0x447220 case 0x89): the stat number, the object, then the number; the object's base stat (0x4B0740) plus the number goes through the stat setter (0x4B0980: a PC or NPC and a stat 0..27 only, then the stat's range). An absent object
                // (a null handle) does nothing, as the original's `if handle != 0`; a stat or object the host does not model fails the line. Adjustments apply in order, at their line when the host takes them (ARC-SCRIPT-4364) and otherwise after the run (sequential adds clamp each time, as the setter does).
                var stat = Get(a, 0);
                if (OptionalObject(a, 1) is { } who)
                {
                    if (!AdjustStats.CanAdjustStat(who, stat)) throw new UnansweredStop();
                    var delta = Get(a, 2);
                    // ARC-SCRIPT-4364 (ledger IAT15): applied at its line when the host takes it (a later stat read is the host's own); collected, with the overlay that stops a later read of the stat, otherwise.
                    var request = new ScrStateRequest(ScrStateKind.AdjustStat, who, stat, delta);
                    if (!StateAppliedAtAction(request))
                    {
                        _states.Add(request);
                        _shared.AdjustedStats.Add((who, stat));
                    }
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetReaction:
            {
                // GR1 (0x447A5A): the first object of operand 0 and of operand 1 (0x44B960), the standard effective reaction of the first toward
                // the second (0x4C0CC0) into the number operand 2. The original reads an absent object's null handle through the object pool
                // (undefined); the run stops here as at every other object read. A host that cannot answer fails the line.
                var npc = Object(a, 0, line);
                var pc = Object(a, 1, line);
                Set(a, 2, Reactions.ReactionOf(npc, pc) ?? throw new UnansweredStop(), line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.UseItemWithSkill:
            {
                // SX3: source, item, target, skill and modifier go unchanged to the source's use-item-with-skill goal, whose answer the
                // run ignores; an absent target queues nothing (the starter's null test), nor does an absent source (its gate refuses).
                var source = OptionalObject(a, 0); var item = OptionalObject(a, 1); var target = OptionalObject(a, 2);
                var skill = Get(a, 3); var modifier = Get(a, 4);
                if (source is { } user && target is { } on) _skillUses.Add(new(user, item, on, skill, modifier));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.AddEffect:
            case ScrCatalogue.Action.RemoveEffect:
            {
                // WE1: every object operand 0 names, then the effect number (and the cause for an add), as read.
                var effect = Get(a, 1);
                var add = a.Type == ScrCatalogue.Action.AddEffect;
                var cause = add ? Get(a, 2) : 0;
                // ARC-SCRIPT-4360 (IAT14): applied at its line when the host takes it, so a later line reads the effect's stat changes from the live host.
                foreach (var obj in Objects(a, 0)) CollectOrApplyEffect(new(add ? ScrEffectChange.Add : ScrEffectChange.Remove, obj, effect, cause));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ToggleState:
            case ScrCatalogue.Action.Kill:
            {
                // SU6, PM1: each object of operand 0 in turn (0x44B4E0's list); toggle state flips its "off" flag, kill is a death with no
                // killer. An empty list does nothing.
                var change = a.Type == ScrCatalogue.Action.Kill ? ScrObjectStateChange.Kill : ScrObjectStateChange.ToggleOff;
                foreach (var obj in Objects(a, 0))
                {
                    var request = new ScrObjectStateRequest(change, obj);
                    // ARC-SCRIPT-4357 (IAT11): applied at its line, the live host answers a later dead or switched-off test, so the overlay is not written.
                    if (StateAppliedAtAction(request)) continue;
                    _shared.ObjectStates.Add(request);
                    if (change == ScrObjectStateChange.Kill) _shared.Killed.Add(obj);
                    else if (!_shared.Toggled.Remove(obj)) _shared.Toggled.Add(obj);
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.MagickTechAdjustment:
            {
                // WE2: the value, the item and its owner, then (ratio × value + 50) / 100 into operand 3, with the original's 32-bit wrap of
                // the product and the sum and its division, which truncates toward zero. An absent object or one the host does not know
                // stops the run (the original reads a null handle's fields).
                var value = Get(a, 0);
                var item = Object(a, 1, line); var owner = Object(a, 2, line);
                var ratio = Items.PowerRatio(item, owner) ?? throw new MissingObjectStop(line);
                Set(a, 3, unchecked(ratio * value + 50) / 100, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetMagickTechAdjustment:
            {
                // CP7 (0x44933F): the value, the item, the attacker and the target, then (100 − the cancel chance 0x461620) × value / 100 into operand 4, with the original's 32-bit wrap of the product and its division, which truncates toward
                // zero. An absent object or one the host does not know stops the run (the original reads a null handle's fields).
                var value = Get(a, 0);
                var item = Object(a, 1, line); var attacker = Object(a, 2, line);
                // TZ29: a run without an extra object (the wield-off 30077, point 25) passes the null handle on, and 0x461620 reads pool slot 0's type as the target's, with no null test (a technical bug): a target that is not there is no critter here, in both modes, and no chance is asked.
                var percent = (ScrFocusKind)a.Kind(3) == ScrFocusKind.ExtraObject && _roles.Extra is null
                    ? 0 : MagickTech.MagickCancelPercent(item, attacker, Object(a, 3, line)) ?? throw new MissingObjectStop(line);
                Set(a, 4, unchecked((100 - percent) * value) / 100, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.PlayScriptEyeCandy:
            {
                // WE4: the table entry, then the object; an absent object shows nothing (the original passes a null handle on).
                var number = Get(a, 0);
                if (OptionalObject(a, 1) is { } on) _shared.EyeCandies.Add(new(number, on));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.PlaySpellEyeCandy:
            case ScrCatalogue.Action.StopScriptEyeCandy:
            {
                // WE11, WE12 (ARC-SCRIPT-1734, 0x447220 cases 0x68 and 0x7C): the number, then the object, as play script eye candy (120); an absent object does nothing. Play spell (104, 0x456E60) shows the spell eye candy
                // entry number % 10 + number / 10 × 6; stop script (124, 0x44C800 → 0x4CD940) takes the script eye candy of that number off the object. Both are presentation and never change what the run reads.
                var number = Get(a, 0);
                if (OptionalObject(a, 1) is { } on)
                    _shared.EyeCandies.Add(new(number, on, a.Type == ScrCatalogue.Action.PlaySpellEyeCandy ? ScrEyeCandyKind.PlaySpell : ScrEyeCandyKind.StopScript));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.DistanceBetween:
            {
                // HW3: the first objects of operands 0 and 1 (0x44B960), their tile distance (0x441AE0 → 0x4B96F0: the larger of the two axis
                // differences, as WorldTravelGeometry.Distance, which this assembly cannot reference) into operand 2, cut to 32 bits as the
                // original stores it. An absent object, or one without a place, stops the run (the original reads a null handle's location).
                var from = World.Location(Object(a, 0, line)) ?? throw new MissingObjectStop(line);
                var to = World.Location(Object(a, 1, line)) ?? throw new MissingObjectStop(line);
                Set(a, 2, unchecked((int)Math.Max(Math.Abs(from.X - to.X), Math.Abs(from.Y - to.Y))), line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetLocation:
            {
                // GL1 (0x4498.., action table entry 94): the first object of operand 0 (0x44B960) goes to the object field reader (0x406DA0, field 2, the location), whose 64-bit answer is stored as its low half
                // (the tile x) into operand 1 and its high half (the tile y) into operand 2, each cut to 32 bits. An absent object, or one without a place, stops the run (the original reads a null handle's location).
                var at = World.Location(Object(a, 0, line)) ?? throw new MissingObjectStop(line);
                Set(a, 1, unchecked((int)at.X), line);
                Set(a, 2, unchecked((int)at.Y), line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetHitPoints:
            case ScrCatalogue.Action.GetFatiguePoints:
            {
                // VT1, VT2 (0x447220 cases 107 and 108): the first object of operand 0 (0x44B960, no null test), its current points (the maximum minus the damage: 0x43D600, 0x45D700) into operand 1 and its maximum
                // (0x43D5A0, 0x45D670) into operand 2, each by the value store (0x44BB50). An absent object stops the run (the original reads a null handle's fields); a host that cannot answer (an object that is no
                // PC or NPC it knows) fails the line.
                var who = Object(a, 0, line);
                var points = (a.Type == ScrCatalogue.Action.GetHitPoints ? Vitals.HitPoints(who) : Vitals.FatiguePoints(who)) ?? throw new UnansweredStop();
                Set(a, 1, points.Current, line);
                Set(a, 2, points.Maximum, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.HealPoison:
            {
                // VT3 (case 128, 0x44A766 to 0x44A7B6): every object of operand 0 in list order and the amount of operand 1; the run goes on. The level change itself is the host's (ObjectStates).
                var amount = Get(a, 1);
                foreach (var obj in Objects(a, 0)) CollectOrApply(new(ScrObjectStateChange.HealPoison, obj, amount));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetFaction:
            {
                // HW4: the first object of operand 0 and the faction; an absent object changes nothing (0x45D0C0 returns at a null handle).
                var faction = Get(a, 1);
                if (OptionalObject(a, 0) is { } obj) { _shared.ObjectStates.Add(new(ScrObjectStateChange.SetFaction, obj, faction)); _shared.FactionSet.Add(obj); }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetSocialClass:
            case ScrCatalogue.Action.GetOrigin:
            case ScrCatalogue.Action.GetFaction:
            {
                // CQ1–CQ3 (0x447220 cases 0x26, 0x27, 0x59): the first object of operand 0 (0x44B960) and the store of operand 1; the NPC's field through the getter (0x45D010 social class, 0x45D290 origin, 0x45D080 faction), 0 for any other object type. An absent object
                // stops the run (the project rule of the single-object reads); a host that cannot answer fails the line. A faction the run's own set faction wrote is not read back (the host applies after the run).
                var obj = Object(a, 0, line);
                if (a.Type == ScrCatalogue.Action.GetFaction && _shared.FactionSet.Contains(obj)) throw new UnansweredStop();
                var value = (a.Type switch
                {
                    ScrCatalogue.Action.GetSocialClass => CritterFields.SocialClassOf(obj),
                    ScrCatalogue.Action.GetOrigin => CritterFields.OriginOf(obj),
                    _ => CritterFields.FactionOf(obj),
                }) ?? throw new UnansweredStop();
                Set(a, 1, value, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetArmor:
            {
                // AR1–AR3 (0x447220 case 0x20): the first object of operand 0 (0x44B960, one object: a group kind gives the first follower or the triggerer) and the store of operand 1 (0x44BB50); the value is the armour part of the object's current art
                // id (field 1, 0x504030), 0 for an art that is no critter's or monster's. An absent object stops the run; a host that cannot answer fails the line.
                var value = CritterFields.ArmorOf(Object(a, 0, line)) ?? throw new UnansweredStop();
                Set(a, 1, value, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetWeaponType:
            {
                // MSC3 (0x447220 case 0x46): the first object of operand 0 and the store of operand 1. An absent object stops the run (the original reads an inventory of none, open); an unknown answer fails the line.
                var value = ItemArt.WeaponType(Object(a, 0, line)) ?? throw new UnansweredStop();
                Set(a, 1, value, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetArmorCoverage:
            {
                // MSC5 (case 0x6F): no object, an object that is no item and an item that is no armour all store -1.
                var value = OptionalObject(a, 0) is { } item ? ItemArt.ArmorCoverage((ScrObjectRef)item) ?? throw new UnansweredStop() : -1;
                Set(a, 1, value, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetScrollDistance:
            {
                // MSC1, MSC2 (case 0x5A, 0x40E8B0): the installed game's scroll distance switch is on (the command-line option, 10 when absent), so the value is the player's perception / 2 + 3, truncating toward zero; 0 without a player.
                var value = _host.Player() is { } player ? (Stats.EffectiveStat(player, PerceptionStat) ?? throw new UnansweredStop()) / 2 + 3 : 0;
                Set(a, 0, value, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ToggleInvulnerability:
            {
                // CQ4 (case 0x39): each object of operand 0 in list order (0x44B4E0); the flag 0x400000 is flipped at once in the original, so a later invulnerable test of the run reads the flipped state through the parity set. An empty list does nothing.
                foreach (var obj in Objects(a, 0))
                {
                    _shared.ObjectStates.Add(new(ScrObjectStateChange.ToggleInvulnerability, obj));
                    if (!_shared.InvulnerabilityToggled.Remove(obj)) _shared.InvulnerabilityToggled.Add(obj);
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.Rename:
            {
                // CQ5 (case 0x5C): the first object of operand 0 and the number of operand 1, written to the object's name field (0x4EFDD0 with field 0x16) with no type test. An absent object changes nothing (a project choice, as for set faction: the original writes
                // through a null handle).
                var name = Get(a, 1);
                if (OptionalObject(a, 0) is { } obj) { _shared.ObjectStates.Add(new(ScrObjectStateChange.Rename, obj, name)); _shared.Names[obj] = name; }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.Destroy:
            case ScrCatalogue.Action.StopAttacking:
            {
                // TD1, TD3: the first object of operand 0 (0x44B960) goes to the object destroy (0x43CCA0) or to stop attacking (0x4AA4A0), and the
                // run goes on. An absent object changes nothing (a project choice: both read the null handle's fields).
                var change = a.Type == ScrCatalogue.Action.Destroy ? ScrObjectStateChange.Destroy : ScrObjectStateChange.StopAttacking;
                if (OptionalObject(a, 0) is { } obj)
                {
                    var request = new ScrObjectStateRequest(change, obj);
                    if (change != ScrObjectStateChange.Destroy || !StateAppliedAtAction(request)) _shared.ObjectStates.Add(request);
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.WalkTo:
            case ScrCatalogue.Action.RunTo:
            {
                // GT154, GT158: the first object of operand 0 and the tile of operands 1 and 2 go to the host, and the run goes on (the answer of the starter is
                // ignored). An absent object changes nothing. The original ORs X's sign extension into Y (a negative X gives Y = -1, GT158): the request keeps
                // the values as read and the host starts nothing for a negative tile; a tile past the map is the planner's failure.
                var x = Get(a, 1);
                var y = Get(a, 2);
                var change = a.Type == ScrCatalogue.Action.WalkTo ? ScrObjectStateChange.WalkTo : ScrObjectStateChange.RunTo;
                if (OptionalObject(a, 0) is { } obj) _shared.ObjectStates.Add(new(change, obj, x, y));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.TransformObject:
            {
                // TI5: the run's attachee becomes a new object of the basic prototype of operand 0. The host applies it and reads the attachee in the later requests of the run as that object; an absent attachee changes nothing (a project choice:
                // the original reads the null handle's location).
                var prototype = Get(a, 0);
                if (_roles.Attachee is { } attachee)
                {
                    _shared.ObjectStates.Add(new(ScrObjectStateChange.Transform, attachee, prototype));
                    // ARC-SCRIPT-2440 (TI5, F11): the original writes the new handle into the run's own record, so the later actions of the run (and of the scripts it calls) name the new object. A host that applies the transform
                    // (IScrHost.RebindsTransformedAttachee) rebinds this placeholder to it; the other hosts keep the old attachee, which they read after the transform themselves.
                    if (_host.RebindsTransformedAttachee)
                    {
                        var made = ScrTransformedObject.Placeholder(attachee.Map, ++_shared.Transforms);
                        _shared.Made[made] = prototype;
                        _roles = _roles with { Attachee = made };
                    }
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.MakeFollow:
            {
                // TI6: the first object of operand 0 follows the first object of operand 1, the follow check skipped (force 1); nothing without both (a project choice: the original reads null handles). The run goes on.
                if (OptionalObject(a, 0) is { } follower && OptionalObject(a, 1) is { } leader)
                {
                    var request = new ScrObjectStateRequest(ScrObjectStateChange.MakeFollow, follower, Other: leader);
                    if (!AppliedAtAction(request)) _shared.ObjectStates.Add(request);
                    _shared.InlineLeaders.Add((follower, leader));
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.Attack:
            {
                // TI6: the first object of operand 1 attacks every object of operand 0 in list order; nothing without an attacker (a project choice). The run goes on.
                if (OptionalObject(a, 1) is { } attacker)
                    foreach (var victim in Objects(a, 0)) CollectOrApply(new(ScrObjectStateChange.Attack, victim, Other: attacker));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.CritterDisband:
            {
                // NS1: the first object of operand 0 goes to the disband (0x45DFC0, force 1); the run goes on. An absent object changes nothing (a project choice: the original reads the null handle's fields).
                if (OptionalObject(a, 0) is { } obj) { _shared.ObjectStates.Add(new(ScrObjectStateChange.Disband, obj)); _shared.Disbanded.Add(obj); _shared.InlineLeaders.Add((obj, null)); }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetReaction:
            case ScrCatalogue.Action.AdjustReaction:
            {
                // NS2: the first object of operand 0 (the NPC) and of operand 1 (the PC) and the number; the original adds the number (31) or the number less the standard reaction (30) through 0x4C0DE0, which acts
                // for an NPC and a PC only. Nothing without both objects (a project choice). The run goes on.
                var value = Get(a, 2);
                var change = a.Type == ScrCatalogue.Action.SetReaction ? ScrObjectStateChange.SetReaction : ScrObjectStateChange.AdjustReaction;
                if (OptionalObject(a, 0) is { } npc && OptionalObject(a, 1) is { } pc)
                {
                    var request = new ScrObjectStateRequest(change, npc, value, Other: pc);
                    if (!AppliedAtAction(request)) _shared.ObjectStates.Add(request);
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetDayStandpoint:
            case ScrCatalogue.Action.SetNightStandpoint:
            case ScrCatalogue.Action.SetDayStandpointEx:
            case ScrCatalogue.Action.SetNightStandpointEx:
            {
                // NS3: the first object of operand 0, the x and y of operands 1 and 2; the original ORs X's sign extension into the second word (a negative X gives −1 there), so the request carries that word. The extended actions
                // also read a map number from operand 3 (the host writes it as the NPC's teleport map). An absent object changes nothing (a project choice). The run goes on.
                var x = Get(a, 1);
                var y = Get(a, 2) | (x >> 31);
                var day = a.Type is ScrCatalogue.Action.SetDayStandpoint or ScrCatalogue.Action.SetDayStandpointEx;
                int? map = a.Type is ScrCatalogue.Action.SetDayStandpointEx or ScrCatalogue.Action.SetNightStandpointEx ? Get(a, 3) : null;
                if (OptionalObject(a, 0) is { } npc) _shared.ObjectStates.Add(new(day ? ScrObjectStateChange.SetDayStandpoint : ScrObjectStateChange.SetNightStandpoint, npc, x, y, Map: map));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ChangeArtNumber:
            {
                // NS5: every object of operand 0 in list order and the art number of operand 1; the run goes on.
                var number = Get(a, 1);
                foreach (var obj in Objects(a, 0)) _shared.ObjectStates.Add(new(ScrObjectStateChange.ChangeArtNumber, obj, number));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.CreateItem:
            {
                // WO1 (0x447220 case 0x42): the prototype number of operand 0 (+20 for the file, as create object) and the first object of operand 1, the holder; the new object is made at the holder's location and, when it is an item, put into its inventory.
                // An absent holder creates nothing (a project choice: the original reads the null handle's location). The run goes on whatever the host does with it.
                var prototype = Get(a, 0);
                if (OptionalObject(a, 1) is { } holder) CollectOrApply(new(ScrObjectStateChange.CreateItem, holder, prototype));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.TransferItem:
            {
                // WO2 (case 0x29): the name number of operand 0, the first objects of operands 1 (the holder) and 2 (the new holder); the item is found in the holder's own list (0x462480) and inserted into the other's (0x4617F0). Nothing without both objects.
                var name = Get(a, 0);
                if (OptionalObject(a, 1) is { } from && OptionalObject(a, 2) is { } to) CollectOrApply(new(ScrObjectStateChange.TransferItem, from, name, Other: to));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetLockState:
            {
                // WO3 (case 0x35): the first object of operand 0 and the state of operand 1 (1 locks, any other value unlocks). An absent object changes nothing.
                var state = Get(a, 1);
                if (OptionalObject(a, 0) is { } lockable) CollectOrApply(new(ScrObjectStateChange.SetLockState, lockable, state));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ToggleOpenClosed:
            {
                // WO4 (case 0x58): the first object of operand 0, a portal (opened or closed at once) or a container (opened or closed by one frame); any other object type does nothing. The run keeps the state the toggle leaves, so its later obj is open tests read it.
                if (OptionalObject(a, 0) is not { } toggled) return (Step.Next, 0);
                // ARC-SCRIPT-4358 (IAT12): applied at its line, the live host answers a later obj is open test, so the overlay is not written.
                var toggle = new ScrObjectStateRequest(ScrObjectStateChange.ToggleOpenClosed, toggled);
                if (StateAppliedAtAction(toggle)) return (Step.Next, 0);
                var open = _shared.OpenStates.TryGetValue(toggled, out var left) ? left : WorldObjects.IsOpen(toggled) ?? false;
                _shared.OpenStates[toggled] = !open && (WorldObjects.CanOpen(toggled) ?? false);
                _shared.ObjectStates.Add(toggle);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetWrittenStart:
            {
                // WO6 (case 0x5E): the first object of operand 0 and the start of operand 1; the field is written for a written item (type 13) only, which the host decides.
                var start = Get(a, 1);
                if (OptionalObject(a, 0) is { } written) _shared.ObjectStates.Add(new(ScrObjectStateChange.SetWrittenStart, written, start));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ToggleSectorBlocked:
            {
                // WO5 (case 0x6A): the sector of the two numbers (y ORed with x's sign word) is put on the blocked list when it is not on it and taken off when it is; the request carries the state it ends in.
                var x = Get(a, 0);
                var y = Get(a, 1) | (x >> 31);
                var blocked = !SectorIsBlockedNow(x, y);
                _shared.SectorBlocked[(x, y)] = blocked;
                _shared.WorldChanges.Add(new(ScrWorldChange.SectorBlocked, x, y, blocked));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ToggleMonsterGenerator:
            {
                // WO9 (case 0x6E): bit 0x80 of the slot's byte is set when clear and cleared when set; a slot outside 0..255 changes nothing (0x4BABF0 and 0x4BABD0 test the range).
                var slot = Get(a, 0);
                if (slot is < 0 or > 255) return (Step.Next, 0);
                var blocked = !GeneratorIsBlockedNow(slot);
                _shared.GeneratorBlocked[slot] = blocked;
                _shared.WorldChanges.Add(new(ScrWorldChange.GeneratorBlocked, slot, 0, blocked));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.TouchArt:
            {
                // WO10 (case 0x7B, 0x4EF190 → 0x502290): the original asks the art cache whether the art number is known and uses nothing of the answer; the operand is read, nothing else happens.
                _ = Get(a, 0);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.DestroyItemNamed:
            {
                // WO7 (case 0x7E): the name number of operand 0 and the first object of operand 1; the first item of that name in its own list is destroyed (0x43CCA0). Nothing for an absent object.
                var name = Get(a, 0);
                if (OptionalObject(a, 1) is { } holder) CollectOrApply(new(ScrObjectStateChange.DestroyItemNamed, holder, name));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ToggleItemInventoryDisplay:
            {
                // WO8 (case 0x7F): the first object of operand 0 (an item of type 5..14 only, which the host decides) has bit 0x10 of its item flags flipped.
                if (OptionalObject(a, 0) is { } item) _shared.ObjectStates.Add(new(ScrObjectStateChange.ToggleItemInventoryDisplay, item));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.ChangeScript:
            {
                // NS4 (0x447220 case 99): the first object of operand 0, the attachment point of operand 1 and the script number of operand 2. The slot of the point keeps its local flags and counters and takes the number;
                // for the run's own attachee and point (at any call depth: the exe tests the event's object and point only) the number is the run's own change (the original writes its pending result), so it takes effect when the run ends as change this script does
                // (a call-ex callee's result is written back to the object by call-ex; a called script's is dropped, as its stack copy is in the original); any other slot is written as call-ex's are. An object with no slot at the point gets a new one (project choice: flags and counters 0; the original starts from an unread stack buffer). A point outside 0..35 ends the dispatch
                // (the original indexes past the object's script array); an absent object changes nothing (a project choice).
                var point = Get(a, 1);
                var number = Get(a, 2);
                if (OptionalObject(a, 0) is not { } obj) return (Step.Next, 0);
                if (point is < 0 or >= ScrPoint.Count) throw new CallRefusedStop(ScrStop.CallExPoint);
                if (_roles.Attachee == obj && point == _point) { _changedNumber = number; return (Step.Next, 0); }
                var held = HeldSlot(obj, point) ?? new ScrSlot(0, 0, 0);
                var stored = held with { Script = number };
                if (SlotAppliedAtAction(new(ScrSource.Object, obj, point, stored))) return (Step.Next, 0);
                _shared.Slots[(obj, point)] = stored;
                _shared.SlotWrites.RemoveAll(w => w.Source == ScrSource.Object && w.Point == point && w.Attachee == obj);
                _shared.SlotWrites.Add(new(ScrSource.Object, obj, point, stored));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GiveSpellMastery:
            {
                // SC5: the first object of operand 0 (0x44B960) and the college of operand 1 go to the mastery setter (0x4EF080, then 0x4B1CF0); the run goes on. An absent object changes nothing (a project choice: the original reads
                // the null handle's type field). The college is not range-checked.
                var college = Get(a, 1);
                if (OptionalObject(a, 0) is { } obj) _shared.ObjectStates.Add(new(ScrObjectStateChange.GiveSpellMastery, obj, college));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.Damage:
            case ScrCatalogue.Action.DamageUnresistable:
            {
                // GT194: every object of operand 0 in list order, the amount of operand 1 and the damage type of operand 2; the run goes on (GT154). The type is not range-checked in the original; the host does nothing for one outside 0..4.
                var amount = Get(a, 1);
                var type = Get(a, 2);
                var change = a.Type == ScrCatalogue.Action.Damage ? ScrObjectStateChange.Damage : ScrObjectStateChange.DamageUnresistable;
                foreach (var obj in Objects(a, 0)) CollectOrApply(new(change, obj, amount, type));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.HealHitPoints:
            {
                // GT196: every object of operand 0 in list order, the amount of operand 1; the run goes on (GT154).
                var amount = Get(a, 1);
                foreach (var obj in Objects(a, 0)) CollectOrApply(new(ScrObjectStateChange.HealHitPoints, obj, amount));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.CastSpell:
            case ScrCatalogue.Action.CastFreeSpell:
            case ScrCatalogue.Action.CastUnresistableSpellBy:
            case ScrCatalogue.Action.CastFreeUnresistableSpell:
            {
                // GT183: operand 0 the caster (the first object), operand 1 the spell, operand 2 the target (the first object); 118 adds flag 0x2, 121 flag 0x4, 122 both. The run goes on (GT154). A missing target casts nothing
                // (a project choice: the original's invocation takes a null handle); a missing caster is a cast with none (GT184).
                var spell = Get(a, 1);
                var flags = a.Type switch
                {
                    ScrCatalogue.Action.CastFreeSpell => ScrCastFlags.Free,
                    ScrCatalogue.Action.CastUnresistableSpellBy => ScrCastFlags.Unresistable,
                    ScrCatalogue.Action.CastFreeUnresistableSpell => ScrCastFlags.Free | ScrCastFlags.Unresistable,
                    _ => ScrCastFlags.None,
                };
                if (OptionalObject(a, 2) is { } target) _shared.ObjectStates.Add(new(ScrObjectStateChange.CastSpell, target, spell, (int)flags, OptionalObject(a, 0)));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.CastSpellOn:
            case ScrCatalogue.Action.CastUnresistableSpellOn:
            {
                // GT183/GT184: operand 0 the spell, operand 1 the target (the first object); no caster, so no casting goal; 136 adds flag 0x4.
                var spell = Get(a, 0);
                var flags = a.Type == ScrCatalogue.Action.CastUnresistableSpellOn ? ScrCastFlags.Unresistable : ScrCastFlags.None;
                if (OptionalObject(a, 1) is { } target) _shared.ObjectStates.Add(new(ScrObjectStateChange.CastSpell, target, spell, (int)flags));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.StopSpellOnObject:
            {
                // RM6 (0x44A895, entry 130): operand 0 the spell (a value), operand 1 the object (the first of its list); nothing without one (the original's test of the handle), the answer of 0x4593F0 is not read. The run goes on.
                var spell = Get(a, 0);
                if (OptionalObject(a, 1) is { } obj) _shared.ObjectStates.Add(new(ScrObjectStateChange.StopSpell, obj, spell));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.BecomeProne:
            {
                // GT187: every object of operand 0 in list order; the run goes on (GT154).
                foreach (var obj in Objects(a, 0)) _shared.ObjectStates.Add(new(ScrObjectStateChange.BecomeProne, obj));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.StealCoins:
            {
                // GT164: the first object of operand 0 steals from the first object of operand 1; nothing without both (the original reads null handles' fields; a project choice). The run goes on (GT154).
                if (OptionalObject(a, 0) is { } thief && OptionalObject(a, 1) is { } victim) _shared.ObjectStates.Add(new(ScrObjectStateChange.StealCoins, thief, Other: victim));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.PerformAnimation:
            {
                // GT155: the first object of operand 0 and the animation number of operand 1; the answer of the starter is ignored (GT154).
                var animation = Get(a, 1);
                if (OptionalObject(a, 0) is { } obj) _shared.ObjectStates.Add(new(ScrObjectStateChange.PerformAnimation, obj, animation));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.HealFatigue:
            {
                // GT162: every object of operand 0 in list order, the amount of operand 1; the run goes on (GT154).
                var amount = Get(a, 1);
                foreach (var obj in Objects(a, 0)) CollectOrApply(new(ScrObjectStateChange.HealFatigue, obj, amount));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.Random:
            {
                // PG5: the bounds in either order, both included, into operand 2 (the session's generator stands in for the original's 15-bit
                // one, so a span above 32,768 is covered in both modes).
                var low = Get(a, 0); var high = Get(a, 1);
                Set(a, 2, World.Random(Math.Min(low, high), Math.Max(low, high)), line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.LoopFor:
            {
                // PG7: a loop for inside a running loop does nothing (the original logs an error). Otherwise the list is filled once, the line
                // after the loop for remembered and the first object made the current looped object; an empty list goes on after its loop end.
                if (_loop is not null) return (Step.Next, 0);
                var list = Objects(a, 0);
                _loopReturn = line + 1;
                if (list.Count == 0) return (Step.Jump, ScrAdmission.AfterLoopEnd(_program, line));
                _loop = list; _loopIndex = 0; _looped = list[0];
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.LoopEnd:
            {
                // PG7: without a running loop nothing happens (the original logs an error); otherwise the next object and back to the line after
                // the loop for, or, after the last, the loop is cleared and the run goes on (the current looped object stays the last one).
                if (_loop is not { } running) return (Step.Next, 0);
                if (++_loopIndex < running.Count) { _looped = running[_loopIndex]; return (Step.Jump, _loopReturn); }
                _loop = null;
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.LoopBreak:
            {
                // PG15 (0x447220 entry 20): without a running loop nothing happens (the original logs an error); otherwise the loop is cleared (the current
                // looped object stays as it is) and the run goes on after the first loop end following the loop for (0x44BC60, the empty list's search).
                if (_loop is null) return (Step.Next, 0);
                _loop = null;
                return (Step.Jump, ScrAdmission.AfterLoopEnd(_program, _loopReturn - 1));
            }
            case ScrCatalogue.Action.CreateObject:
            {
                // PG1: the prototype number (as named; PG8's +20 is the host's) next to the first object operand 1 names; an absent object creates
                // nothing (the original would place it at a null handle's location). The tile and the object are the host's.
                var prototype = Get(a, 0);
                if (OptionalObject(a, 1) is { } near)
                {
                    // ARC-SCRIPT-4358 (IAT12): made at its line, the same guard as a kill's.
                    var creation = new ScrCreateRequest(prototype, near);
                    if (!(_options.ApplyCreationAtAction is { } make && NothingCollected() && make(creation))) _shared.Creations.Add(creation);
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.RemoveThisScript: _changedNumber = 0; return (Step.Next, 0);
            case ScrCatalogue.Action.ChangeThisScript:
            {
                // The original stores any value; −1 is its "no change" sentinel (admission refuses a literal outside
                // 0..99999 as project strictness).
                _changedNumber = Get(a, 0);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetLocalFlag: _localFlags |= 1u << LocalFlag(Get(a, 0), line); return (Step.Next, 0);
            case ScrCatalogue.Action.ClearLocalFlag: _localFlags &= ~(1u << LocalFlag(Get(a, 0), line)); return (Step.Next, 0);
            case ScrCatalogue.Action.Assign: Set(a, Get(a, 1), line); return (Step.Next, 0);
            case ScrCatalogue.Action.Add: Set(a, unchecked(Get(a, 1) + Get(a, 2)), line); return (Step.Next, 0);
            case ScrCatalogue.Action.Subtract: Set(a, unchecked(Get(a, 1) - Get(a, 2)), line); return (Step.Next, 0);
            case ScrCatalogue.Action.Multiply: Set(a, unchecked(Get(a, 1) * Get(a, 2)), line); return (Step.Next, 0);
            case ScrCatalogue.Action.Divide:
            {
                // X7: the original stores the signed quotient and nothing for a divisor of 0 (ledger
                // X7). int.MinValue / −1 faults the original's idiv; both modes store the wrapped quotient instead.
                var dividend = Get(a, 1); var divisor = Get(a, 2);
                if (divisor != 0) Set(a, divisor == -1 && dividend == int.MinValue ? int.MinValue : dividend / divisor, line);
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetStoryState: Set(a, Story(), line); return (Step.Next, 0);
            case ScrCatalogue.Action.SetStoryState:
            {
                // The original only ever raises the story state (0x4450A0).
                var value = Get(a, 0);
                if (value > Story())
                {
                    // ARC-SCRIPT-4359 (IAT13): applied at its line, the story state the later lines read is the host's own.
                    var raised = _options.ApplyStateAtAction is not null && !StateWritesCollected() && _options.ApplyStateAtAction(new ScrEffects(null, null, Array.Empty<ScrFlagWrite>(), value));
                    if (raised) _storyBefore = _story = null; else _story = value;
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetGlobalFlag: WriteGlobalFlags([(GlobalFlag(Get(a, 0), line), true)]); return (Step.Next, 0);
            case ScrCatalogue.Action.ClearGlobalFlag: WriteGlobalFlags([(GlobalFlag(Get(a, 0), line), false)]); return (Step.Next, 0);
            case ScrCatalogue.Action.SetGlobalQuestState:
            {
                // SQ7 (0x4C51C0, case 17 at 0x4475F3): a quest's game-wide state is final once completed (4) or botched (6); otherwise only those two values are stored (any other request
                // returns 2 and changes nothing). The request is asked of the host only when it changes the state as the run sees it.
                var quest = Get(a, 0); var state = Get(a, 1);
                if (GlobalQuest(quest) is not (4 or 6) && state is 4 or 6)
                {
                    var request = new ScrStateRequest(ScrStateKind.GlobalQuestState, null, quest, state);
                    if (!StateAppliedAtAction(request))
                    {
                        _shared.GlobalQuests[quest] = state;
                        _states.Add(request);
                    }
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.AddBlessing:
            case ScrCatalogue.Action.RemoveBlessing:
            case ScrCatalogue.Action.AddCurse:
            case ScrCatalogue.Action.RemoveCurse:
            {
                // SQ8 (0x4C42F0, 0x4C4450, 0x4C3E40, 0x4C3FA0; cases 25 to 28): the number, then every object operand 1 names in list order; a PC only (BC3–BC5, the host decides what an object is).
                var number = Get(a, 0);
                var (kind, curse, add) = a.Type switch
                {
                    ScrCatalogue.Action.AddBlessing => (ScrStateKind.AddBlessing, false, true),
                    ScrCatalogue.Action.RemoveBlessing => (ScrStateKind.RemoveBlessing, false, false),
                    ScrCatalogue.Action.AddCurse => (ScrStateKind.AddCurse, true, true),
                    _ => (ScrStateKind.RemoveCurse, true, false),
                };
                foreach (var obj in Objects(a, 1))
                {
                    var request = new ScrStateRequest(kind, obj, number);
                    if (StateAppliedAtAction(request)) continue;
                    _states.Add(request);
                    if (_host.IsPc(obj)) _shared.Blessings[(obj, curse, number)] = add;
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.QuellRumor:
            {
                // SQ9 (0x4C5690, case 51 at 0x4484D8): the rumor, then the first object operand 1 names, which must be the local player; an absent object asks for nothing.
                var rumor = Get(a, 0);
                if (OptionalObject(a, 1) is { } obj)
                {
                    var request = new ScrStateRequest(ScrStateKind.QuellRumor, obj, rumor);
                    if (!StateAppliedAtAction(request))
                    {
                        _states.Add(request);
                        if (_host.IsPc(obj)) _shared.Quelled.Add(rumor);
                    }
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GiveQuestExperience:
            {
                // SQ10 (case 63 at 0x448B57): the first object of operand 0, then the quest experience level of operand 1 (0x4C53C0 looks up the experience of a level, as the quest state's completion
                // does with the quest's own level), given to a PC (0x45F110). An absent object asks for nothing.
                var who = OptionalObject(a, 0);
                var level = Get(a, 1);
                if (who is { } pc) AddQuestRequest(new(ScrStateKind.QuestExperience, pc, level));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GrantFatePoint:
            {
                // SQ11 (case 117 at 0x44A2B3): one fate point (stat 20 plus one, FT7, FT8) for the first object of operand 0 when it is a PC.
                if (OptionalObject(a, 0) is { } who) CollectOrApplyState(new(ScrStateKind.FatePoint, who, 0));
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.SetPcQuestUnbotched:
            {
                // SQ12 (0x4C5070, case 119 at 0x44A39F): the objects of operand 0, then the quest of operand 1; a quest whose game-wide state is botched (6) goes back to 2 and a PC's record loses its botched mark.
                var quest = Get(a, 1);
                foreach (var obj in Objects(a, 0))
                {
                    var request = new ScrStateRequest(ScrStateKind.QuestUnbotched, obj, quest);
                    if (StateAppliedAtAction(request)) continue;
                    _states.Add(request);
                    if (_host.IsPc(obj) && GlobalQuest(quest) == 6) _shared.GlobalQuests[quest] = 2;
                }
                return (Step.Next, 0);
            }
            case ScrCatalogue.Action.GetDaySinceStartup:
            case ScrCatalogue.Action.GetCurrentHour:
            case ScrCatalogue.Action.GetCurrentMinute:
            case ScrCatalogue.Action.GetHoursSinceStartup:
            {
                // SQ5 (cases 96, 97, 98, 105; 0x45A8D0, 0x45A870, 0x45A8B0, 0x45A890): the game clock into the number store of operand 0. A host with no clock fails the line.
                var time = Storyline.Time() ?? throw new UnansweredStop();
                Set(a, unchecked((int)(a.Type switch
                {
                    ScrCatalogue.Action.GetDaySinceStartup => time.DaySinceStartup(),
                    ScrCatalogue.Action.GetCurrentHour => time.Hour,
                    ScrCatalogue.Action.GetCurrentMinute => time.Minute,
                    _ => time.HoursSinceStartup(),
                })), line);
                return (Step.Next, 0);
            }
            default: throw new InvalidOperationException("Action outside the interpreter's set.");
        }
    }

    // ARC-SCRIPT-050 (FL2–FL4): the PC is the first PC in the game-window rectangle around the triggerer (0x440FC0 with the PC mask 0x8000);
    // without one nothing is read or floated. Without a triggerer nothing happens either (a project choice: the original passes the null handle
    // to the list, whose location read was not traced). Then operand 0 selects the DLG line of the running script (the number this run
    // executes, as print line) and each object of operand 1 in list order gets it floated, with that PC as the dialog's PC. The attachee is
    // not needed (unlike print line). The callback test and the DLG load are the host's.
    [OriginalFunction(0x44B1F0, OriginalFunctionScope.Partial)]
    private void FloatLine(ScrClause a)
    {
        if (_roles.Triggerer is not { } around || World.CrittersInVicinity(around).Where(_host.IsPc).Select(o => (ScrObjectRef?)o).FirstOrDefault() is not { } pc) return;
        var at = Get(a, 0);
        foreach (var speaker in Objects(a, 1)) _shared.Floats.Add(new(_number, at, speaker, pc));
    }

    [OriginalFunction(0x44B030, OriginalFunctionScope.Partial)]
    private void Call(int script, int line, ScrObjectRef? triggerer, ScrObjectRef? attachee)
    {
        if (_depth + 1 > _options.MaxCallDepth || !ScrStackBudget.HasRoom) throw new CallRefusedStop(ScrStop.CallDepth);
        var lookup = _host.Script(script);
        // A missing script runs nothing (the original's runner returns); an unreadable one is not the original's missing file.
        if (ScrDispatcher.Unavailable(lookup) is { } unavailable)
        {
            if (unavailable == ScrStop.MissingScript) return;
            throw new CallRefusedStop(ScrStop.UnreadableScript);
        }
        var program = lookup.Program!;
        // The runner's gates (E4, E5): a trap script and a monster generator attachee run nothing.
        if (ScrDispatcher.IsTrapScript(script, program)) return;
        if (attachee is { } generator && _host.IsMonsterGenerator(generator)) return;
        var number = script;
        var fresh = new ScrSlot(script, program.InitialLocalFlags, program.InitialCounters);
        // ARC-SCRIPT-2198 (exe read, 0x44B030 -> 0x4449B0): the callee runs through the event runner at the caller's point, so at the dialog point it meets the dialog gates on its attachee (E6) as an event does: a dead NPC without
        // the callee's death-speech file flag or a surrendered one without its surrender-speech flag runs nothing, a mind-controlled one runs 2188 in place of the callee (the callee's own flags and counters kept).
        if (_point == ScrPoint.Dialog && attachee is { } gated)
        {
            var state = _host.DialogState(gated);
            if ((state & ScrDialogState.Dead) != 0 && (program.FileFlags & ScrCatalogue.FileFlag.DeathSpeech) == 0) return;
            if ((state & ScrDialogState.Surrendered) != 0 && (program.FileFlags & ScrCatalogue.FileFlag.SurrenderSpeech) == 0) return;
            if ((state & ScrDialogState.MindControlled) != 0)
            {
                number = ScrDispatcher.MindControlScript;
                var swapped = _host.Script(number);
                if (ScrDispatcher.Unavailable(swapped) is { } absent)
                {
                    if (absent == ScrStop.MissingScript) return;
                    throw new CallRefusedStop(ScrStop.UnreadableScript);
                }
                program = swapped.Program!;
            }
        }
        // ARC-SCRIPT-046: the callee runs at the caller's point (0x44B030 copies it), where its dialog action stores its flags.
        new ScrInterpreter(program, number, fresh with { Script = number }, program.FileFlags,
            new(triggerer, attachee, null), _host, _options, _shared, _depth + 1, _point).Run(line);
    }

    // The slot of an object's point as the dispatch holds it: a write earlier in the dispatch first, else the host's (of a made object, ARC-SCRIPT-3658, its prototype's).
    private ScrSlot? HeldSlot(ScrObjectRef obj, int point) =>
        _shared.Slots.TryGetValue((obj, point), out var written) ? written
        : _shared.Made.TryGetValue(obj, out var prototype) && _host.AnswersTransformedSlots ? _host.TransformedSlot(prototype, point)
        : _host.Slot(obj, point);

    /// <summary>
    /// ARC-SCRIPT-046: the dialog action of a called script (0x447282, ledger X11) before its conversation starts: the attachee's slot
    /// of the run's point takes the run's local flags and counters when they differ, its script number kept (no attachee, no store).
    /// The slot is read as call-ex reads one (a change earlier in the dispatch first) and kept in <see cref="ScrEffects.SlotWrites"/>.
    /// </summary>
    private void StoreDialogSlot()
    {
        if (_roles.Attachee is not { } attachee) return;
        var slot = _shared.Slots.TryGetValue((attachee, _point), out var written) ? written : _host.Slot(attachee, _point) ?? new ScrSlot(0, 0, 0);
        if (slot.LocalFlags == _localFlags && slot.Counters == _counters) return;
        var stored = slot with { LocalFlags = _localFlags, Counters = _counters };
        if (SlotAppliedAtAction(new(ScrSource.Object, attachee, _point, stored))) return;
        _shared.Slots[(attachee, _point)] = stored;
        _shared.SlotWrites.Add(new(ScrSource.Object, attachee, _point, stored));
    }

    // ARC-SCRIPT-4083: tile script 1779 draws random(0, 2) into local variable 0, makes it × 2 + 5 and line 5 jumps there; the run-to actions are
    // on lines 6, 8 and 10, each followed by a return. The lines' shape is checked too, so changed script data runs as written.
    private bool IsCreatureRunJump(int target) => _number == 1779 && _line == 5 && target is 5 or 7 or 9 && _program.Count == 12 &&
        Is(2, ScrCatalogue.Action.Random, (0, 0), (1, 2)) && Is(3, ScrCatalogue.Action.Multiply, (2, 2)) && Is(4, ScrCatalogue.Action.Add, (2, 5)) &&
        _program.Lines[5].OnTrue is { Type: ScrCatalogue.Action.Goto } jump && jump.Kind(0) == (byte)ScrValueKind.LocalVariable && jump.Values[0] == 0 &&
        new[] { 6, 8, 10 }.All(i => _program.Lines[i].OnTrue.Type == ScrCatalogue.Action.RunTo && _program.Lines[i + 1].OnTrue.Type == ScrCatalogue.Action.ReturnSkipDefault);

    private bool Is(int line, int type, params (int Slot, int Value)[] operands) =>
        _program.Lines[line].OnTrue is { } action && action.Type == type && operands.All(o => action.Values[o.Slot] == o.Value);

    // ARC-SCRIPT-4041: 30294 call-exes line 6 of 30293, its adding loop's "goto 3"; the removal loop starts on line 7. The line's
    // shape is checked too, so changed script data runs as written.
    private bool IsHelmetRemovalCall(int callee, ScrProgram program, int line) => _number == 30294 && callee == 30293 && line == 6 && program.Count > 7 &&
        program.Lines[6].OnTrue is { Type: ScrCatalogue.Action.Goto } jump && jump.Values[0] == 3;

    /// <summary>
    /// ARC-SCRIPT-042, WE3: call-ex runs the object's attachment of the point as an event of its own (0x441980): the object's slot, the
    /// triggerer, no extra object, from the line; its result is ignored and the caller goes on. The run shares the dispatch's effects,
    /// global overlay and bounds; its changed slot is kept for <see cref="ScrEffects.SlotWrites"/> and read by a later call-ex of the same
    /// slot. No slot, script 0, a missing or trap script and a monster generator run nothing, as for an event. ARC-SCRIPT-047: the dialog
    /// point (a heartbeat's opening talk, ledger TG5) meets the runner's dialog gates as an event does (E6, 0x4449B0): a dead NPC without
    /// the death-speech file flag or a surrendered one without the surrender-speech flag runs nothing, a mind-controlled one runs 2188 in
    /// place of its own (its own number kept); a dialog action in the callee stores the run's flags and counters in the very slot the
    /// call-ex then writes back (X11), so the writeback is the slot it leaves; a callee that reaches call script is refused (the called
    /// script would skip the gates). Project limits: an absent object stops the caller's run; the
    /// use point (the trap spot is not modelled for a nested run) fails the line; a trap object whose script becomes 0 is destroyed instead of its writeback, and a point
    /// outside 0..35 or the dialog-override slot ends it (<see cref="ScrStop.CallExPoint"/>).
    /// </summary>
    [OriginalFunction(0x44B170, OriginalFunctionScope.Partial)]
    private void CallEx(ScrObjectRef? attachee, int point, int line, ScrObjectRef? triggerer, int at)
    {
        if (attachee is not { } obj) throw new MissingObjectStop(at);
        // ARC-SCRIPT-2440: the made object has no slot yet, unless the host answers its prototype's (ARC-SCRIPT-3658).
        if (ScrTransformedObject.Is(obj) && !_host.AnswersTransformedSlots) throw new UnansweredStop();
        if (point is < 0 or >= ScrPoint.Count || point == ScrPoint.DialogOverride) throw new CallRefusedStop(ScrStop.CallExPoint);
        if (point == ScrPoint.Use)
            throw new LineFailedStop(ScrCatalogue.Action.CallScriptEx);
        if (_depth + 1 > _options.MaxCallDepth || !ScrStackBudget.HasRoom) throw new CallRefusedStop(ScrStop.CallDepth);
        var slot = HeldSlot(obj, point);
        if (slot is not { Script: not 0 } own) return;
        var lookup = _host.Script(own.Script);
        if (ScrDispatcher.Unavailable(lookup) is { } unavailable)
        {
            if (unavailable == ScrStop.MissingScript) return;
            throw new CallRefusedStop(ScrStop.UnreadableScript);
        }
        var program = lookup.Program!;
        if (ScrDispatcher.IsTrapScript(own.Script, program) || _host.IsMonsterGenerator(obj)) return;
        var number = own.Script;
        // The auto-removal flag is read from the attachment's own script, as for an event (RunObject).
        var ownFlags = program.FileFlags;
        if (point == ScrPoint.Dialog)
        {
            // E6 (0x4449B0, ledger TG5): the gates read the NPC's own file flags before a mind-controlled swap.
            var state = _host.DialogState(obj);
            if ((state & ScrDialogState.Dead) != 0 && (program.FileFlags & ScrCatalogue.FileFlag.DeathSpeech) == 0) return;
            if ((state & ScrDialogState.Surrendered) != 0 && (program.FileFlags & ScrCatalogue.FileFlag.SurrenderSpeech) == 0) return;
            if ((state & ScrDialogState.MindControlled) != 0)
            {
                number = ScrDispatcher.MindControlScript;
                var swapped = _host.Script(number);
                if (ScrDispatcher.Unavailable(swapped) is { } absent)
                {
                    if (absent == ScrStop.MissingScript) return;
                    throw new CallRefusedStop(ScrStop.UnreadableScript);
                }
                program = swapped.Program!;
            }
        }
        // ARC-SCRIPT-4041 (ledger IV115): the installed call of the helmet's removal loop names the line before it.
        if (!_options.Rules.HelmetUnwieldKeepsEffect && IsHelmetRemovalCall(number, program, line)) line++;
        var writes = _shared.SlotWrites.Count;
        var ran = new ScrInterpreter(program, number, own, ownFlags, new(triggerer, obj, null), _host, _options, _shared, _depth + 1, point).Run(line);
        // A mind-controlled run keeps the NPC's own number whatever 2188 did to its own.
        var run = number == own.Script ? ran : ran with { Slot = ran.Slot with { Script = own.Script } };
        if (run.Slot == own) return;
        // ARC-SCRIPT-3565 (E3, 0x441980: the nested entry point): a trap object whose script became 0 is destroyed instead of the writeback; the callee's own writes of this slot are dropped with it, those of earlier calls stay (the original had stored them).
        if (run.Slot.Script == 0 && _host.IsTrapObject(obj))
        {
            for (var i = _shared.SlotWrites.Count - 1; i >= writes; i--)
                if (_shared.SlotWrites[i] is { Source: ScrSource.Object, Point: var dropped } gone && dropped == point && gone.Attachee == obj) _shared.SlotWrites.RemoveAt(i);
            _shared.ObjectStates.Add(new(ScrObjectStateChange.Destroy, obj));
            return;
        }
        if (SlotAppliedAtAction(new(ScrSource.Object, obj, point, run.Slot))) return;
        _shared.Slots[(obj, point)] = run.Slot;
        // The callee's own dialog store of this slot (StoreDialogSlot) is superseded by the writeback; earlier call-exes keep theirs.
        for (var i = _shared.SlotWrites.Count - 1; i >= writes; i--)
            if (_shared.SlotWrites[i] is { Source: ScrSource.Object, Point: var p } w && p == point && w.Attachee == obj) _shared.SlotWrites.RemoveAt(i);
        _shared.SlotWrites.Add(new(ScrSource.Object, obj, point, run.Slot));
    }

    [OriginalFunction(0x44BA70, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x444E30, OriginalFunctionScope.Full)]
    [OriginalFunction(0x444DB0, OriginalFunctionScope.Full)]
    [OriginalFunction(0x444CF0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x444C80, OriginalFunctionScope.Partial)]
    private int Get(ScrClause c, int slot)
    {
        var index = c.Value(slot);
        return (ScrValueKind)c.Kind(slot) switch
        {
            // PG6: the shift by eight times the index keeps five bits, so any index reads counter (index mod 4).
            ScrValueKind.Counter => (int)((_counters >> CounterShift(index)) & 0xFF),
            ScrValueKind.LocalVariable => _locals[index],
            ScrValueKind.Number => index,
            ScrValueKind.GlobalFlag => Flag(index) ? 1 : 0,
            ScrValueKind.GlobalVariable => GlobalVariable(index),
            // GV3, GV4: the operand packs the object in its high 16 bits and the index in its low 16; any object but a PC reads 0 (0x444DB0, 0x444E30).
            ScrValueKind.PcVariable => PcStore(index) is { } variable ? PcVariable(variable) : 0,
            ScrValueKind.PcFlag => PcStore(index) is { } flag ? PcFlag(flag) ? 1 : 0 : 0,
            _ => throw new InvalidOperationException("Value kind outside the interpreter's set."),
        };
    }

    // Operand 0 is the store of every writing action in the set but get object type (operand 1), get skill (operand 2) and the
    // magick-tech adjustment (operand 3); admission refuses a number literal there.
    private void Set(ScrClause c, int value, int line) => Set(c, 0, value, line);

    [OriginalFunction(0x44BB50, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x444E90, OriginalFunctionScope.Full)]
    [OriginalFunction(0x444DF0, OriginalFunctionScope.Full)]
    [OriginalFunction(0x444D20, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x444C90, OriginalFunctionScope.Partial)]
    private void Set(ScrClause c, int slot, int value, int line)
    {
        var index = c.Value(slot);
        switch ((ScrValueKind)c.Kind(slot))
        {
            case ScrValueKind.Counter:
                // X8: the original masks a counter write to its byte (ledger X8).
                _counters = (_counters & ~(0xFFu << CounterShift(index))) | (((uint)value & 0xFF) << CounterShift(index));
                break;
            case ScrValueKind.LocalVariable: _locals[index] = value; break;
            case ScrValueKind.GlobalFlag:
            {
                var writes = new List<(int Index, bool Value)>();
                WriteFlag((i, v) => writes.Add((i, v)), GlobalFlag(index, line), value);
                WriteGlobalFlags(writes);
                break;
            }
            // GV1: a global variable keeps the whole 32-bit value, unmasked (0x444C90).
            case ScrValueKind.GlobalVariable: WriteGlobalVariable(GlobalVariableIndex(index, line), value); break;
            // GV3, GV4: a write to any object but a PC is ignored (0x444DF0, 0x444E90).
            case ScrValueKind.PcVariable: if (PcStore(index) is { } variable) WritePcVariable(variable, value); break;
            case ScrValueKind.PcFlag:
                if (PcStore(index) is { } flag)
                {
                    var writes = new List<(int Index, bool Value)>();
                    WriteFlag((i, v) => writes.Add((i, v)), flag.Index, value);
                    WritePcFlags(flag.Pc, writes);
                }
                break;
            default: throw new InvalidOperationException("Store outside the interpreter's set.");
        }
    }

    private static int CounterShift(int index) => unchecked(8 * index) & 31;

    // X10, and GV4 for the hero's flags (0x444E90 is the same code over field 272): clear the flag's bit, then OR the value shifted to it into
    // the flag's 32-flag word.
    private void WriteFlag(Action<int, bool> flags, int index, int value)
    {
        if (!_options.Rules.GlobalFlagWriteSpills) { flags(index, (value & 1) != 0); return; }
        var bit = index % 32; var word = index - bit;
        var bits = unchecked((uint)(value << bit));
        flags(index, ((bits >> bit) & 1) != 0);
        for (var j = bit + 1; j < 32; j++) if (((bits >> j) & 1) != 0) flags(word + j, true);
    }

    // GV3, GV4: the PC cell the operand names, or null when its object is not a PC. The object is the first of the focus kind in the high 16
    // bits (0x44B960 with value 0, the shift keeps the sign); an absent one stops the run as for any object operand (OV3), and one that is not a
    // PC reads 0 and ignores a write. ARC-DEV-265: the cell is that PC's own (fields 272 and 273 of the object, SA14).
    private (ScrObjectRef Pc, int Index)? PcStore(int packed)
    {
        var obj = FocusObject((ScrFocusKind)(packed >> 16), 0) ?? throw new MissingObjectStop(_line);
        return _host.IsPc(obj) ? (obj, packed & 0xFFFF) : null;
    }

    // ARC-SCRIPT-2410: a quest request is collected and, for a host that applies them as the run goes, told to it at once.
    private void AddQuestRequest(ScrStateRequest request)
    {
        if (!StateAppliedAtAction(request)) _states.Add(request);
        (_host as IScrQuestWrites)?.QuestRequested(request);
    }

    private IScrStoreQueries Stores => _host as IScrStoreQueries
        ?? throw new InvalidOperationException("SCR_STORE_QUERIES_REQUIRED: the admission set holds a global variable, PC variable or PC flag operand and the host cannot answer it.");

    private int GlobalVariable(int index) =>
        _shared.GlobalVariables.TryGetValue(GlobalVariableIndex(index, _line), out var value) ? value : Stores.GlobalVariable(index);

    private int PcVariable((ScrObjectRef Pc, int Index) cell) => _shared.PcVariables.TryGetValue(cell, out var value) ? value : Stores.PcVariable(cell.Pc, cell.Index);

    private bool PcFlag((ScrObjectRef Pc, int Index) cell) => _shared.PcFlags.TryGetValue(cell, out var value) ? value : Stores.PcFlag(cell.Pc, cell.Index);

    private static int GlobalVariableIndex(int index, int line) => index is >= 0 and < ScrCatalogue.GlobalVariables ? index : throw new IndexStop(line);

    // ARC-SCRIPT-4359 (ledger IAT13): the writes of the flag, variable, quest, rumor, blessing, gold and story groups apply at their line when the host takes them (a later line then reads the host's live store); the host applies a one-write
    // ScrEffects by the path the finish uses. Not offered after an earlier collected write of these groups (it would apply after the later one), so the writes of the groups keep the action order among themselves. A write equal to the store's
    // own is no change and asks nothing, as the finish leaves it out.
    private bool StateWritesCollected() =>
        _shared.Flags.Count != 0 || _shared.GlobalVariables.Count != 0 || _shared.PcVariables.Count != 0 || _shared.PcFlags.Count != 0 || _shared.Story != _shared.StoryBefore || _shared.States.Count != 0
        || _shared.GlobalQuests.Count != 0 || _shared.Quelled.Count != 0 || _shared.Learned.Count != 0 || _shared.Blessings.Count != 0 || _shared.GoldChanges.Count != 0 || _shared.TownMaps.Count != 0
        || _shared.EffectChanges.Count != 0;

    private bool CanApplyState => _options.ApplyStateAtAction is not null && !StateWritesCollected();

    private bool StateAppliedAtAction(ScrStateRequest request) => CanApplyState
        && _options.ApplyStateAtAction!(new ScrEffects(null, null, Array.Empty<ScrFlagWrite>(), null, states: [request]));

    private void CollectOrApplyState(ScrStateRequest request)
    {
        if (!StateAppliedAtAction(request)) _states.Add(request);
    }

    private void WriteGlobalFlags(IReadOnlyList<(int Index, bool Value)> writes)
    {
        if (CanApplyState)
        {
            var changed = writes.Where(w => w.Value != Flag(w.Index)).Select(w => new ScrFlagWrite(w.Index, w.Value)).ToArray();
            if (changed.Length == 0 || _options.ApplyStateAtAction!(new ScrEffects(null, null, changed, null))) return;
        }
        foreach (var (index, value) in writes) _flags[index] = value;
    }

    private void WriteGlobalVariable(int index, int value)
    {
        if (CanApplyState && (value == Stores.GlobalVariable(index)
            || _options.ApplyStateAtAction!(new ScrEffects(null, null, Array.Empty<ScrFlagWrite>(), null, stores: new ScrStoreWrites([new ScrVariableWrite(index, value)], [], []))))) return;
        _shared.GlobalVariables[index] = value;
    }

    private void WritePcVariable((ScrObjectRef Pc, int Index) cell, int value)
    {
        if (CanApplyState && (value == Stores.PcVariable(cell.Pc, cell.Index)
            || _options.ApplyStateAtAction!(new ScrEffects(null, null, Array.Empty<ScrFlagWrite>(), null, stores: new ScrStoreWrites([], [new ScrPcVariableWrite(cell.Pc, cell.Index, value)], []))))) return;
        _shared.PcVariables[cell] = value;
    }

    private void WritePcFlags(ScrObjectRef pc, IReadOnlyList<(int Index, bool Value)> writes)
    {
        if (CanApplyState)
        {
            var changed = writes.Where(w => w.Value != Stores.PcFlag(pc, w.Index)).Select(w => new ScrPcFlagWrite(pc, w.Index, w.Value)).ToArray();
            if (changed.Length == 0 || _options.ApplyStateAtAction!(new ScrEffects(null, null, Array.Empty<ScrFlagWrite>(), null, stores: new ScrStoreWrites([], [], changed)))) return;
        }
        foreach (var (index, value) in writes) _shared.PcFlags[(pc, index)] = value;
    }

    // ARC-SCRIPT-4359 (IAT13): a slot of another object's point (a change script, a dialog action's store, a call script ex callee's result) applies at its line when the host stores it, so a later read of it is the host's. Not offered after an
    // earlier collected slot write, object state, creation or world change (the finish applies those before the slots).
    private bool SlotAppliedAtAction(ScrWriteback write) => _options.ApplySlotAtAction is { } apply && _shared.SlotWrites.Count == 0 && _shared.ObjectStates.Count == 0 && _shared.Creations.Count == 0
        && _shared.WorldChanges.Count == 0 && apply(write);

    // The store changes the run leaves: a value equal to the store's own is no change.
    private ScrStoreWrites? StoreWrites()
    {
        var shared = _shared;
        if (shared.GlobalVariables.Count == 0 && shared.PcVariables.Count == 0 && shared.PcFlags.Count == 0) return null;
        var globals = shared.GlobalVariables.Where(p => p.Value != Stores.GlobalVariable(p.Key)).Select(p => new ScrVariableWrite(p.Key, p.Value)).ToArray();
        var variables = shared.PcVariables.Where(p => p.Value != Stores.PcVariable(p.Key.Pc, p.Key.Index)).Select(p => new ScrPcVariableWrite(p.Key.Pc, p.Key.Index, p.Value)).ToArray();
        var flags = shared.PcFlags.Where(p => p.Value != Stores.PcFlag(p.Key.Pc, p.Key.Index)).Select(p => new ScrPcFlagWrite(p.Key.Pc, p.Key.Index, p.Value)).ToArray();
        return globals.Length + variables.Length + flags.Length == 0 ? null : new ScrStoreWrites(globals, variables, flags);
    }

    // One object of a guard condition's list (the single-object arms above, with the run's renames for is named).
    private bool GuardHolds(ScrClause c, ScrObjectRef obj) => c.Type == ScrCatalogue.Condition.IsNamed && _shared.Names.TryGetValue(obj, out var renamed) ? !Queries.IsMindControlled(obj) && renamed == Get(c, 1)
        : ScrGuards.Holds(c.Type, obj, Get(c, 1), c.Type == ScrCatalogue.Condition.PcQuestState ? Get(c, 2) : 0, Queries);

    private ScrObjectRef Object(ScrClause c, int slot, int line) => OptionalObject(c, slot) ?? throw new MissingObjectStop(line);

    // The original turns the seconds into a 32-bit millisecond count, raises 0 to 1 (sub_45A950) and multiplies by 8, so
    // 0 seconds is 8 game ms. TE1: Original keeps the 32-bit wrap; Steamwoven computes without wrapping and reads a
    // negative count as 0. A product that wraps to 0 still waits 1 ms.
    private long CallDelay(int seconds)
    {
        if (_options.Rules.CallDelayWraps)
        {
            var ms = unchecked((uint)(seconds * 1000));
            return Math.Max(1L, unchecked(Math.Max(1u, ms) * 8u));
        }
        return seconds <= 0 ? 8L : seconds * 8000L;
    }

    // ARC-SCRIPT-2824 (TQ17): call script at. The operand is reduced to a day with the signed C remainder (a negative operand stays negative), the clock's seconds of the day
    // (counted from the start hour) are taken off, a negative difference gets one day added, and the seconds become milliseconds with 0 raised to 1, as call in's
    // (sub_45A950). Original keeps what a negative operand leaves (the 32-bit count read unsigned, a huge delay); Steamwoven reduces the operand to 0..86399 first, so every
    // delay is at most a day. A target equal to now fires in 1 ms, not tomorrow.
    private long CallAtDelay(int operand, ScrGameTime time)
    {
        var target = _options.Rules.CallDelayWraps ? operand % 86_400 : (int)(((long)operand % 86_400 + 86_400) % 86_400);
        var seconds = target - time.SecondsSinceStartHour();
        if (seconds < 0) seconds += 86_400;
        var ms = unchecked((uint)(seconds * 1000));
        return Math.Max(1L, _options.Rules.CallDelayWraps ? ms : seconds * 1000L);
    }

    private ScrObjectRef? OptionalObject(ScrClause c, int slot) => FocusObject((ScrFocusKind)c.Kind(slot), c.Value(slot));

    [OriginalFunction(0x44B960, OriginalFunctionScope.Partial)]
    private ScrObjectRef? FocusObject(ScrFocusKind kind, int value) => kind switch
    {
        ScrFocusKind.Triggerer => _roles.Triggerer,
        ScrFocusKind.Attachee => _roles.Attachee,
        ScrFocusKind.ExtraObject => _roles.Extra,
        ScrFocusKind.Player => _host.Player(),
        // OV4: an object variable never assigned in this run names no object.
        ScrFocusKind.LocalObject => _objects[value],
        // PG7: the current looped object, none before the run's first loop.
        ScrFocusKind.CurrentLoopedObject => _looped,
        // FK3: a leader's first direct follower (0x44B960), none without one.
        ScrFocusKind.EveryFollower or ScrFocusKind.AnyFollower => Followers() is { Count: > 0 } followers ? followers[0] : null,
        // A group's first object (0x44B960), none for an empty one.
        ScrFocusKind.EverySceneryInVicinity or ScrFocusKind.AnySceneryInVicinity or ScrFocusKind.EveryoneInVicinity or ScrFocusKind.AnyoneInVicinity or ScrFocusKind.EveryPortalInVicinity
            or ScrFocusKind.EveryContainerInVicinity or ScrFocusKind.AnyContainerInVicinity or ScrFocusKind.EveryItemInVicinity
            => Vicinity(kind) is { Count: > 0 } list ? list[0] : null,
        // GF1, GF4: the group's first object, the triggerer's first follower, or the triggerer when it has none.
        ScrFocusKind.EveryoneInGroup or ScrFocusKind.AnyoneInGroup => Group() is { Count: > 0 } group ? group[0] : null,
        _ => throw new InvalidOperationException("Focus kind outside the interpreter's set."),
    };

    // The objects an object operand names, as the original's list (0x44B4E0): one for a single-object focus kind, none for an absent
    // one; ARC-WORLD-081: the vicinity's scenery for focus kinds 15 and 16 (ARC-SCRIPT-2321: one case in the original, the condition tail tells them apart); ARC-SCRIPT-047: its PCs and NPCs for focus kinds 8 and 9.
    [OriginalFunction(0x44B4E0, OriginalFunctionScope.Partial)]
    private IReadOnlyList<ScrObjectRef> Objects(ScrClause c, int slot) => (ScrFocusKind)c.Kind(slot) switch
    {
        ScrFocusKind.EveryFollower or ScrFocusKind.AnyFollower => Followers(),
        ScrFocusKind.EverySceneryInVicinity or ScrFocusKind.AnySceneryInVicinity or ScrFocusKind.EveryoneInVicinity or ScrFocusKind.AnyoneInVicinity or ScrFocusKind.EveryPortalInVicinity
            or ScrFocusKind.EveryContainerInVicinity or ScrFocusKind.AnyContainerInVicinity or ScrFocusKind.EveryItemInVicinity => Vicinity((ScrFocusKind)c.Kind(slot)),
        ScrFocusKind.EveryoneInGroup or ScrFocusKind.AnyoneInGroup => Group(),
        _ => OptionalObject(c, slot) is { } obj ? [obj] : [],
    };

    // GF1–GF3: the triggerer's direct followers in array order (the host's answer, the first ScrWorld.VicinityListCap under the Original profile, where the builder's copy loop stops there), then the triggerer itself; no filter. The original reads no
    // triggerer-less case (the object accessor has no null guard in the export), so the project's list is empty then.
    private IReadOnlyList<ScrObjectRef> Group()
    {
        if (_roles.Triggerer is not { } leader) return [];
        return [.. DirectFollowers(leader), leader];
    }

    // ARC-SCRIPT-1899: both operands are read first (a missing second object stops the run as before), then the leader is compared with the second object by the host's identity test.
    private bool FollowsObject(ScrObjectRef critter, ScrObjectRef leader) => LeaderOf(critter) is { } found && _host.SameObject(found, leader);

    // ARC-SCRIPT-1899: the critter's leader as the run has left it: the last make follow or disband of the dispatch on the same object (told by the host's identity test), else the host's own answer.
    private ScrObjectRef? LeaderOf(ScrObjectRef critter)
    {
        for (var i = _shared.InlineLeaders.Count - 1; i >= 0; i--)
            if (_host.SameObject(_shared.InlineLeaders[i].Follower, critter)) return _shared.InlineLeaders[i].Leader;
        return _host.Leader(critter);
    }

    // The leader's direct followers from the host (GF2, FK2): the first ScrWorld.VicinityListCap under the Original profile; a follower the run itself disbanded (held until applied) is already off the array in the original.
    private IEnumerable<ScrObjectRef> DirectFollowers(ScrObjectRef leader)
    {
        var followers = Groups.FollowersOf(leader) ?? throw new InvalidOperationException("SCR_GROUP_FOLLOWERS_NULL");
        if (_shared.Disbanded.Count > 0) followers = followers.Where(follower => !_shared.Disbanded.Contains(follower)).ToArray();
        return _options.Rules.VicinityListCapped ? followers.Take(ScrWorld.VicinityListCap) : followers;
    }

    // PG3, TG4: the scenery (type mask 0x8) or the PCs and NPCs (0x18000) around the run's attachee (none without one), the first 100
    // under the original's rule.
    private IReadOnlyList<ScrObjectRef> Vicinity(ScrFocusKind kind)
    {
        if (_roles.Attachee is not { } centre) return [];
        // ARC-SCRIPT-2440: around the object a transform made (not made yet while the run is read) is not answerable; the line fails rather than loop over nobody.
        if (ScrTransformedObject.Is(centre) && !_host.AnswersTransformedVicinity) throw new UnansweredStop();
        var list = (kind is ScrFocusKind.EverySceneryInVicinity or ScrFocusKind.AnySceneryInVicinity ? World.SceneryInVicinity(centre) : kind == ScrFocusKind.EveryPortalInVicinity ? Portals.PortalsInVicinity(centre) : kind is ScrFocusKind.EveryContainerInVicinity or ScrFocusKind.AnyContainerInVicinity ? Containers.ContainersInVicinity(centre) :
            kind == ScrFocusKind.EveryItemInVicinity ? Lying.ItemsInVicinity(centre) : World.CrittersInVicinity(centre))
            ?? throw new InvalidOperationException("SCR_WORLD_VICINITY_NULL");
        return _options.Rules.VicinityListCapped && list.Count > ScrWorld.VicinityListCap ? list.Take(ScrWorld.VicinityListCap).ToArray() : list;
    }

    // FK1, FK2 (0x44B4E0 cases 2 and 3 over 0x4411C0): the direct followers of the run's triggerer (field +8, not the attachee), none without a triggerer (the original has no null test; what it does then is not read).
    private IReadOnlyList<ScrObjectRef> Followers() => _roles.Triggerer is { } leader ? [.. DirectFollowers(leader)] : [];

    private IScrWorldQueries World => _host as IScrWorldQueries
        ?? throw new InvalidOperationException("SCR_WORLD_QUERIES_REQUIRED: the admission set holds random, loop for or a vicinity focus kind and the host cannot answer it.");

    private IScrGroupQueries Groups => _host as IScrGroupQueries
        ?? throw new InvalidOperationException("SCR_GROUP_QUERIES_REQUIRED: the admission set holds a group or follower focus kind and the host cannot answer it.");

    private IScrItemVicinityQueries Lying => _host as IScrItemVicinityQueries
        ?? throw new InvalidOperationException("SCR_ITEM_VICINITY_QUERIES_REQUIRED: the admission set holds the item vicinity focus kind and the host cannot answer it.");

    private IScrPortalQueries Portals => _host as IScrPortalQueries
        ?? throw new InvalidOperationException("SCR_PORTAL_QUERIES_REQUIRED: the admission set holds the portal vicinity focus kind and the host cannot answer it.");

    private IScrContainerQueries Containers => _host as IScrContainerQueries
        ?? throw new InvalidOperationException("SCR_CONTAINER_QUERIES_REQUIRED: the admission set holds a container vicinity focus kind and the host cannot answer it.");

    private IScrAreaQueries Areas => _host as IScrAreaQueries
        ?? throw new InvalidOperationException("SCR_AREA_QUERIES_REQUIRED: the admission set holds get area and the host cannot answer it.");

    // The basic (0..11) and tech (12..15) skill numbers.
    private const int SkillNumbers = 16;
    // ARC-MAGIC-041 (TI8): the ammunition type the use ammunition units action spends: the power cells.
    private const int PowerCellAmmoType = 2;

    private IScrSkillQueries Skills => _host as IScrSkillQueries
        ?? throw new InvalidOperationException("SCR_SKILL_QUERIES_REQUIRED: the admission set holds get skill and the host cannot answer it.");

    // GS2: the stat number of intelligence, the one stat get stat reads differently for a dumb critter.
    private const int DumbStat = 4;
    private const int StrengthStat = 0, DamageBonusStat = 9;

    private IScrReactionQueries Reactions => _host as IScrReactionQueries
        ?? throw new InvalidOperationException("SCR_REACTION_QUERIES_REQUIRED: the admission set holds get reaction and the host cannot answer it.");

    private IScrStatQueries Stats => _host as IScrStatQueries
        ?? throw new InvalidOperationException("SCR_STAT_QUERIES_REQUIRED: the admission set holds get stat and the host cannot answer it.");

    private IScrStatAdjustQueries AdjustStats => _host as IScrStatAdjustQueries
        ?? throw new InvalidOperationException("SCR_STAT_ADJUST_QUERIES_REQUIRED: the admission set holds adjust stat and the host cannot answer it.");

    private IScrVitalQueries Vitals => _host as IScrVitalQueries
        ?? throw new InvalidOperationException("SCR_VITAL_QUERIES_REQUIRED: the admission set holds get hit points or get fatigue points and the host cannot answer it.");

    private IScrCritterStateQueries CritterStates => _host as IScrCritterStateQueries
        ?? throw new InvalidOperationException("SCR_CRITTER_STATE_QUERIES_REQUIRED: the admission set holds a critter-state condition and the host cannot answer it.");

    private const int PerceptionStat = 5;

    private IScrItemArtQueries ItemArt => _host as IScrItemArtQueries
        ?? throw new InvalidOperationException("SCR_ITEM_ART_QUERIES_REQUIRED: the admission set holds get weapon type or get armor coverage and the host cannot answer it.");

    private IScrCritterFieldQueries CritterFields => _host as IScrCritterFieldQueries
        ?? throw new InvalidOperationException("SCR_CRITTER_FIELD_QUERIES_REQUIRED: the admission set holds a critter getter (social class, origin, faction) and the host cannot answer it.");

    private IScrCritterQueries Critters => _host as IScrCritterQueries
        ?? throw new InvalidOperationException("SCR_CRITTER_QUERIES_REQUIRED: the admission set holds the animal condition and the host cannot answer it.");

    private IScrMagickTechQueries MagickTech => _host as IScrMagickTechQueries
        ?? throw new InvalidOperationException("SCR_MAGICK_TECH_QUERIES_REQUIRED: the admission set holds get magick-tech adjustment and the host cannot answer it.");

    private IScrItemQueries Items => _host as IScrItemQueries
        ?? throw new InvalidOperationException("SCR_ITEM_QUERIES_REQUIRED: the admission set holds an item question the host cannot answer.");

    // SG6: the objects of a condition's operand 0 that the test holds for; true when at least one does and either all do or the focus kind is
    // one of the "any" kinds (one is enough), false for an empty list.
    private bool HasGoldHolds(ScrClause c, int line)
    {
        var amount = Get(c, 1);
        return ListHolds(c, obj => (GoldOf(obj) ?? throw new MissingObjectStop(line)) >= amount);
    }

    // The gold of an object as the dispatch left it.
    private long? GoldOf(ScrObjectRef obj) => GoldFollowers.GoldHeld(obj) is { } held ? held + _shared.GoldChanges.GetValueOrDefault(obj) : null;

    private IScrGoldFollowerQueries GoldFollowers => _host as IScrGoldFollowerQueries
        ?? throw new InvalidOperationException("SCR_GOLD_FOLLOWER_QUERIES_REQUIRED: the admission set holds a gold or follower command and the host cannot answer it.");

    private bool ListHolds(ScrClause c, Func<ScrObjectRef, bool> test)
    {
        var list = Objects(c, 0);
        var held = list.Count(test);
        return held > 0 && (held == list.Count || (ScrFocusKind)c.Kind(0) is ScrFocusKind.AnyFollower or ScrFocusKind.AnyoneInParty or ScrFocusKind.AnyoneInTeam
            or ScrFocusKind.AnyoneInVicinity or ScrFocusKind.AnyoneInGroup or ScrFocusKind.AnySceneryInVicinity or ScrFocusKind.AnyContainerInVicinity
            or ScrFocusKind.AnyPortalInVicinity or ScrFocusKind.AnyItemInVicinity);
    }

    /// <summary>SC1: the four body-spell bits of the spell flags: body of air 0x4, earth 0x8, fire 0x10, water 0x20.</summary>
    private const int BodySpellFlags = 0x3C, PolymorphedSpellFlag = 0x20000, ShrunkSpellFlag = 0x80000, MirrorImageSpellFlag = 0x40000;

    private bool MonsterOfTypeHolds(ScrClause c, int line)
    {
        var type = Get(c, 1);
        return ListHolds(c, obj => CritterStates.IsMonsterOfType(obj, type) ?? throw new MissingObjectStop(line));
    }

    // CS14 (case 34): the first object of operand 0 (0x44B960), then the range, x and y values (0x44BA70); the object's location (0x406DA0, field 2) against the point by the tile distance 0x4B96F0, which takes the absolute difference of each pair of 32-bit
    // coordinates as unsigned values and keeps the larger. The original builds the point's high word as operand 3 or-ed with the sign of operand 2, so a negative x makes y all ones. The test is distance <= range (signed 64-bit). An absent object, or one without a place, stops the run.
    private bool WithinRange(ScrClause c, int line)
    {
        var who = Object(c, 0, line);
        var range = Get(c, 1); var x = Get(c, 2); var y = Get(c, 3);
        var at = World.Location(who) ?? throw new MissingObjectStop(line);
        var pointX = unchecked((uint)x); var pointY = x < 0 ? uint.MaxValue : unchecked((uint)y);
        var distance = Math.Max(Math.Abs((long)pointX - unchecked((uint)at.X)), Math.Abs((long)pointY - unchecked((uint)at.Y)));
        return distance <= range;
    }

    // SC2–SC4: the value of operand 1 is read once before the list is walked (0x44BA70, as the original does), then the host answers per object; a null stops the run.
    private bool SpellHolds(ScrClause c, int line, Func<ScrObjectRef, int, bool?> test)
    {
        var value = Get(c, 1);
        return ListHolds(c, obj => test(obj, value) ?? throw new MissingObjectStop(line));
    }

    // SQ1–SQ12: the game-wide state of a quest as the run sees it (its own writes first), the held blessing or curse of a PC, a PC's known rumor and a quelled rumor.
    private IScrStoryQueries Storyline => _host as IScrStoryQueries
        ?? throw new InvalidOperationException("SCR_STORY_QUERIES_REQUIRED: the admission set holds a story or time command the host cannot answer.");

    private int GlobalQuest(int quest) => _shared.GlobalQuests.TryGetValue(quest, out var state) ? state : Storyline.GlobalQuestState(quest);

    private bool RumorQuelled(int rumor) => _shared.Quelled.Contains(rumor) || Storyline.RumorQuelled(rumor);

    private bool BlessingHolds(ScrClause c, int line)
    {
        var curse = c.Type == ScrCatalogue.Condition.HasCurse;
        var number = Get(c, 1);
        return ListHolds(c, obj => _shared.Blessings.TryGetValue((obj, curse, number), out var held) ? held : Storyline.HasBlessing(obj, number, curse) ?? throw new MissingObjectStop(line));
    }

    private bool KnownRumor(ScrClause c, int line)
    {
        // A null handle gives false (0x4C58D0: the type test of 0x406CA0 fails), so an absent object is not a missing-object stop.
        var obj = OptionalObject(c, 0);
        var rumor = Get(c, 1);
        if (obj is not { } who) return false;
        return (_shared.Learned.Contains(rumor) && _host.IsPc(who)) || (Storyline.RumorKnown(who, rumor) ?? throw new MissingObjectStop(line));
    }

    // WO4, WO5, WO9: the open state, the sector blocked list and the generator block bits as the run sees them (its own toggles first), then the host's.
    private IScrWorldObjectQueries WorldObjects => _host as IScrWorldObjectQueries
        ?? throw new InvalidOperationException("SCR_WORLD_OBJECT_QUERIES_REQUIRED: the admission set holds a world-object command the host cannot answer.");

    // ARC-SCRIPT-4090, ARC-SCRIPT-4092 (NSC1): the host applies the request inside the action, unless an earlier collected request would be passed. Adjust reaction (IAR2): an
    // object state that names the NPC, or what the original's change reads of the PC (0x4C0DE0: its effects, its charisma). Make follow (IAD1): an earlier make follow or
    // disband (the leaders' arrays keep the order), an object state that names either object, or a transform (the follower can be the object not made yet).
    private bool AppliedAtAction(ScrObjectStateRequest request) => _options.ApplyAtAction is { } apply && request.Other is { } other
        && request.Change switch
        {
            ScrObjectStateChange.AdjustReaction => !Collected(request.Object)
                && !_shared.EffectChanges.Any(earlier => _host.SameObject(earlier.Object, other))
                && !_states.Any(earlier => earlier.Object is { } who && _host.SameObject(who, other) && earlier.Kind is ScrStateKind.AdjustStat or ScrStateKind.AddBlessing
                    or ScrStateKind.RemoveBlessing or ScrStateKind.AddCurse or ScrStateKind.RemoveCurse),
            ScrObjectStateChange.MakeFollow => _shared.Transforms == 0 && !Collected(request.Object) && !Collected(other)
                && !_shared.ObjectStates.Any(earlier => earlier.Change is ScrObjectStateChange.MakeFollow or ScrObjectStateChange.Disband),
            _ => false,
        }
        && apply(request);

    // ARC-SCRIPT-4357 (ledger IAT11): a kill, a toggle state or a destroy applies at its line, as the original's (NSC1: every script it raises runs inside the action and reads what the earlier
    // lines wrote). Not offered after any earlier collected effect, which the host would then apply after the raised scripts ran; once one is collected, every later request is too.
    private bool StateAppliedAtAction(ScrObjectStateRequest request) => _options.ApplyAtAction is { } apply && NothingCollected() && apply(request);

    // ARC-SCRIPT-4360 (ledger IAT14): an add effect or a remove effect applies at its line through the state fragment the story writes use (the host plans and applies it by the finish's own path), not after any earlier collected effect.
    private void CollectOrApplyEffect(ScrEffectRequest request)
    {
        if (!(_options.ApplyStateAtAction is { } apply && NothingCollected() && apply(new ScrEffects(null, null, Array.Empty<ScrFlagWrite>(), null, effectChanges: [request])))) _shared.EffectChanges.Add(request);
    }

    private void CollectOrApply(ScrObjectStateRequest request)
    {
        if (!StateAppliedAtAction(request)) _shared.ObjectStates.Add(request);
    }

    private bool NothingCollected() =>
        _shared.Dialog is null && _shared.Calls.Count == 0 && _shared.Lines.Count == 0 && _shared.Sounds.Count == 0 && _shared.Teleports.Count == 0 && _shared.Schemes.Count == 0
        && _shared.Schematics.Count == 0 && _shared.Readings.Count == 0 && _shared.SkillUses.Count == 0 && _shared.States.Count == 0 && _shared.EffectChanges.Count == 0
        && _shared.EyeCandies.Count == 0 && _shared.Creations.Count == 0 && _shared.ObjectStates.Count == 0 && _shared.AdjustedStats.Count == 0 &&
        _shared.InvulnerabilityToggled.Count == 0 && _shared.FactionSet.Count == 0 && _shared.Names.Count == 0 && _shared.SectorBlocked.Count == 0
        && _shared.GeneratorBlocked.Count == 0 && _shared.OpenStates.Count == 0 && _shared.WorldChanges.Count == 0 && _shared.Floats.Count == 0 && _shared.TownMaps.Count == 0
        && _shared.AmmoUses.Count == 0 && _shared.Fades.Count == 0 && _shared.Slides.Count == 0 && _shared.Newspapers.Count == 0 && _shared.SlotWrites.Count == 0 && _shared.Slots.Count == 0
        && _shared.Flags.Count == 0 && _shared.GlobalVariables.Count == 0 && _shared.PcVariables.Count == 0 && _shared.PcFlags.Count == 0 && _shared.Story == _shared.StoryBefore
        && _shared.GlobalQuests.Count == 0 && _shared.Quelled.Count == 0 && _shared.Learned.Count == 0 && _shared.Blessings.Count == 0 && _shared.GoldChanges.Count == 0;

    private bool Collected(ScrObjectRef obj) =>
        _shared.ObjectStates.Any(earlier => _host.SameObject(earlier.Object, obj) || earlier.Other is { } other && _host.SameObject(other, obj));

    // ARC-SCRIPT-4092 (NSC1, IAD1): the clock jumps inside the fade, so a later call script in counts from the jumped time. Not offered when an earlier collected request would
    // then be applied, and stamped, after the jump.
    private bool FadedAtAction(ScrFade fade) => _options.ApplyFadeAtAction is { } apply
        && _shared.Fades.Count == 0 && _shared.Calls.Count == 0 && _shared.ObjectStates.Count == 0 && _states.Count == 0 && _shared.EffectChanges.Count == 0
        && _shared.Creations.Count == 0 && _shared.WorldChanges.Count == 0 && _shared.AmmoUses.Count == 0 && _shared.Newspapers.Count == 0 && _shared.SkillUses.Count == 0
        && _shared.Teleports.Count == 0 && _shared.Slides.Count == 0
        && apply(fade);

    private bool IsOpenNow(ScrObjectRef obj, int line) => _shared.OpenStates.TryGetValue(obj, out var open) ? open : WorldObjects.IsOpen(obj) ?? throw new MissingObjectStop(line);

    private bool SectorIsBlockedNow(int x, int y)
    {
        var key = (x, y | (x >> 31));
        return _shared.SectorBlocked.TryGetValue(key, out var blocked) ? blocked : WorldObjects.SectorBlocked(key.Item1, key.Item2);
    }

    private bool GeneratorIsBlockedNow(int slot) => slot is >= 0 and <= 255 && (_shared.GeneratorBlocked.TryGetValue(slot, out var blocked) ? blocked : WorldObjects.GeneratorBlocked(slot));

    private IScrSpellQueries Spells => _host as IScrSpellQueries
        ?? throw new InvalidOperationException("SCR_SPELL_QUERIES_REQUIRED: the admission set holds a spell condition and the host cannot answer it.");

    private IScrObjectStateQueries States => _host as IScrObjectStateQueries
        ?? throw new InvalidOperationException("SCR_OBJECT_STATE_QUERIES_REQUIRED: the admission set holds the dead or switched-off condition and the host cannot answer it.");

    private IScrObjectQueries Queries => _host as IScrObjectQueries
        ?? throw new InvalidOperationException("SCR_OBJECT_QUERIES_REQUIRED: the admission set holds a guard condition the host cannot answer.");

    private bool Flag(int index) => _flags.TryGetValue(index, out var value) ? value : _host.GlobalFlag(index);

    private int Story() { _storyBefore ??= _host.StoryState(); return _story ??= _storyBefore.Value; }

    // The original shifts by the number with x86 shl (0x4473C2, 0x4473F5), which uses its low five bits.
    private static int LocalFlag(int index, int line) => index & (ScrCatalogue.LocalFlags - 1);
    private static int GlobalFlag(int index, int line) => index is >= 0 and < ScrCatalogue.GlobalFlags ? index : throw new IndexStop(line);
}
