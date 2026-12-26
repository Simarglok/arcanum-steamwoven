// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>ARC-DEV-316: the item whose use script runs now (the only object <see cref="OtherMapRow"/> answers for), else null.</summary>
    private ScrObjectRef? _itemUse;
    // ARC-SCRIPT-1590: the NPC that uses the item of the run (null: the PC), whose list the destroy of the item in use leaves.
    private ScrObjectRef? _itemUser;
    // ARC-SCRIPT-3942: the item of a RunItemUse run only (a combat point's run also names its attachee in _itemUse), which a transform turns into an item.
    private ScrObjectRef? _usedItem;

    /// <summary>
    /// Runs the object's use script with the PC as the triggerer and applies its effects: the global flags, the deferred
    /// calls, then the object's use slot as map changes (a value equal to the loaded one clears its key). The first teleport of
    /// the player is returned for the caller's transfer; <paramref name="teleportRefusal"/> names why the caller cannot take
    /// it (or null), and then the run is not applied. Another object's teleport is not modelled and leaves the run unapplied.
    /// Effects apply as the run goes: a step the session refuses leaves the earlier ones applied, as for a dialog script.
    /// Printed lines are read for the caller to show; effect sounds wait in the host for the viewer (<see cref="TakeSounds"/>).
    /// </summary>
    [OriginalFunction(0x441980, OriginalFunctionScope.Partial)]
    public AreaScriptedUse Run(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null) => Run(row, rules, teleportRefusal, takesDialog: true);

    /// <summary>
    /// ARC-SCRIPT-4205 (0x57A558, ledger BU4): the use script of a dead target under the pick-pocket cursor, run exactly as <see cref="Run"/> but with the PC as the extra object too; the loot window's own run follows it.
    /// </summary>
    public AreaScriptedUse RunPickPocketCursorUse(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null) =>
        Run(row, rules, teleportRefusal, takesDialog: true, Pc);

    private AreaScriptedUse Run(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal, bool takesDialog, ScrObjectRef? extra = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script Run");
        var used = RunUse(row, rules, teleportRefusal, takesDialog, extra, out var trap);
        return trap is null ? used : used with { Trap = trap };
    }

    /// <summary>
    /// ARC-WORLD-1162 (0x57B180, SWB5): the bed's use script on attachment point 1, run with the hero as triggerer exactly as a use is (<see cref="Run"/>: the trap meeting first, then the script with its effects applied), and
    /// its answer in the hook's terms. A trap that ended the call answers 0 (the entry point's trap branch), so the hero goes on to the seat; a script that ended <i>run default</i>, and a bed with no script on the
    /// point (the entry point's answer for it, SA10), answer 1, which refuses the hero. A run the host does not model (a refused script, a teleport from a bed, a conversation) is <see cref="AreaBedAnswer.NotModelled"/>, except one refused after a line applied at its line, which answers as its script does (ARC-SCRIPT-4463, <see cref="AnswerStands"/>).
    /// </summary>
    public AreaBedScriptRun RunBed(AreaObjectRecord row, ScrRuleProfile rules)
    {
        var used = Run(row, rules, _ => "a teleport from a bed's script is not modelled", takesDialog: false);
        if (used.Trap is { Cancels: true }) return new(AreaBedAnswer.SkipDefault, used);
        // A conversation the script asks for is the viewer's to start (the rest hook then pops the interface stack it stands on), which is not modelled: the run is left unapplied (takesDialog above) and gives no answer.
        // ARC-SCRIPT-4463: a run refused after a line applied answers as its script does; one that asked for a conversation stays unmodelled (see above).
        if (!AnswerStands(used) || used.Run is not { } run || run.Effects.Dialog is not null && used.Outcome != AreaScriptedUseOutcome.NoTeleport) return new(AreaBedAnswer.NotModelled, used);
        return new(run.Outcome == ScrOutcome.RunDefault ? AreaBedAnswer.RunDefault : AreaBedAnswer.SkipDefault, used);
    }

    /// <summary>
    /// ARC-WORLD-110: the trap meeting of a use (<see cref="AreaTraps.Use"/>), asked by <see cref="Run"/> before the use script: null
    /// lets the use go on as before (the object carries no trap, or no trap host is set).
    /// </summary>
    public Func<AreaObjectRecord, AreaTrapMeeting?>? Traps { get; set; }

    private AreaScriptedUse RunUse(AreaObjectRecord row, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal, bool takesDialog, ScrObjectRef? extra, out AreaTrapMeeting? trap)
    {
        trap = null;
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        var entity = EntityId(row);
        if (row.Key.RuntimeMap != _shownMap) return Early(AreaScriptedUseOutcome.Refused, "the object is not on the shown map");
        // The object entry point's spot and trap run (E2, E4) come first; a trap spotted now or a native run fired ends the use (skip
        // default), and an ordinary trap script runs below with the spot decided.
        trap = Traps?.Invoke(row);
        if (trap is { Cancels: true }) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "trap: " + trap.Describe());
        // The clicked row answers for its entity during this run, whichever copy of a repeated id the index kept.
        _clicked = (entity, row);
        try
        {
            var attachee = new ScrObjectRef(_shownMap, entity);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, attachee, Pc, extra), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, teleportRefusal, writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: takesDialog, immediate: scope);
        }
        finally { _clicked = null; }
    }

    /// <summary>
    /// ARC-SKILLS-010: an NPC's catching-thief script (point 11, PP7) after a noticed pick-pocket failure, with the PC (the thief) as the
    /// triggerer (ARC-DEV-246: or <paramref name="thief"/>, an NPC thief of the shown map) and no extra object (ARC-AI-2084: or <paramref name="guarded"/>, the portal, container or scenery a guard witness watches); its slot is kept as map changes (<see cref="SlotProperty"/>). A teleport is not modelled from it and
    /// leaves the run unapplied. The caller reads its outcome: anything but "run default" stops the theft's consequences.
    /// </summary>
    public AreaScriptedUse RunCatchingThief(AreaObjectRecord row, ScrRuleProfile rules, ScrObjectRef? thief = null, ScrObjectRef? guarded = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunCatchingThief");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        var entity = EntityId(row);
        if (!StandsOnShownMap(row, entity)) return Early(AreaScriptedUseOutcome.Refused, "the object is not on the shown map");
        _clicked = (entity, row);
        try
        {
            var attachee = new ScrObjectRef(_shownMap, entity);
            var run = ScrDispatcher.RunObject(new(CatchingThiefPoint, attachee, thief ?? Pc, guarded), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a catching-thief script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = null; }
    }

    /// <summary>
    /// ARC-SCRIPT-2858 (TQ16, exe read 2026-11-19): the caught-thief script (point 33) of <paramref name="thief"/>, an NPC of the shown map, which a noticed failed steal or plant of an NPC thief runs through the script dispatcher (0x441980, 0x4C7160) just before the
    /// victim's catching-thief script (point 11, <see cref="RunCatchingThief"/>): the thief is the attachee, the victim (<paramref name="victim"/>: the hero or an NPC) the triggerer, no extra object here (the original passes the attempt's object), line 0, under
    /// <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). The original ignores the answer (the next call is made whatever it is). A thief that is not a row of the shown map, or has no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunCaughtThief(string thief, ScrObjectRef victim, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunCaughtThief");
        ArgumentNullException.ThrowIfNull(thief); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, thief);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.CaughtThief) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.CaughtThief);
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read", useSlot.Script, ScrPoint.CaughtThief);
        var previous = _clicked;
        _clicked = (thief, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.CaughtThief, attachee, victim, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a caught-thief script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2853 (exe read, ledger PI1, VP6; 0x461AB0 → 0x441980, TQ19): the drop script (point 5) of the item <paramref name="item"/> that the holder <paramref name="holder"/> (the triggerer; the PC's handle for the hero) is about to drop,
    /// run before the no-drop check; no extra object. It uses the same executor and set as <see cref="RunCombatPoint"/> (an item row of the shown map, or a carried item read by identity). Read the answer with <see cref="ItemDropRefuses"/>.
    /// </summary>
    public AreaScriptedUse RunItemDrop(ScrObjectRef item, ScrObjectRef holder, ScrRuleProfile rules) => RunCombatPoint(ScrPoint.Drop, item, holder, null, rules);

    /// <summary>ARC-SCRIPT-2853: whether an item drop run (<see cref="RunItemDrop"/>) refuses the drop: the dispatcher's "skip default" (0 of 0x441980, which a script that runs past its last line ends in too), as for <see cref="TakingDamageVetoes"/>. An item with no script at the point answers run default.</summary>
    public static bool ItemDropRefuses(AreaScriptedUse ran) => TakingDamageVetoes(ran);

    /// <summary>ARC-SCRIPT-2853: whether the host applied an item drop run, or found no script to run (<see cref="AreaScriptedUseOutcome.NoTeleport"/>); a refused or unapplicable run is not modelled and the drop stays unapplied.</summary>
    public static bool ItemDropModelled(AreaScriptedUse ran) => AnswerStands(ran);

    /// <summary>
    /// ARC-SCRIPT-2822 (ledger TQ7; 0x4F2330 → 0x441980 with point 0x1B): the new-sector script (attachment point 27) of <paramref name="follower"/>, a direct follower of the hero: the hero's sector entry (a crossing, and also the arrival, teleport and
    /// placement of mode 2) runs it for every direct follower after the sector's own script (which may be none), the hero as the triggerer, the follower as the attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map changes
    /// (<see cref="SlotProperty"/>). The original tests only the follower's slot and the generator flag: no map, distance, waiting or alive gate, so a follower carried from another map (named by its home map) runs it as well, through its carried body row
    /// (<see cref="AreaScriptWorld.Companions"/>). The answer decides nothing. A follower with no row the host reads, or no script at the point, runs nothing.
    /// </summary>
    [OriginalFunction(0x4F2330, OriginalFunctionScope.Partial)]
    public AreaScriptedUse RunNewSector(ScrObjectRef follower, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunNewSector");
        ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (Row(follower) is not { } row || Slot(follower, ScrPoint.NewSector) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        var previous = _clicked;
        _clicked = (follower.Code, row);
        try
        {
            var scope = new ImmediateScope(_removalMessages.Count);
            var run = ScrDispatcher.RunObject(new(ScrPoint.NewSector, follower, Pc, null), this, ImmediateRun(rules, scope));
            return Finish(run, _ => "a teleport from a new-sector script is not modelled", writeback => WriteObjectSlot(writeback, follower), follower, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2860 (TQ11, exe read 2026-11-19, UL1-UL3): the unlock script (attachment point 3) of <paramref name="target"/>, a portal or container of the shown map, which both open attempts (0x4AEB70, 0x4AED80) run through the script
    /// dispatcher (0x441980) before the lock test: the opener (<paramref name="opener"/>: the PC or an NPC) as the triggerer, the object as the attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map
    /// changes (<see cref="SlotProperty"/>). The attempt reads the answer (<see cref="UnlockRefused"/>: 0 refuses the opening). A target that is not a row of the shown map, or has no script at the point, runs nothing. The original has no guard; a script
    /// whose effects open or toggle its own object reaches the attempt again nested, so a run of the same object inside its own run is not made (another object's attempt runs) (<see cref="AreaScriptedUseOutcome.Refused"/>).
    /// </summary>
    public AreaScriptedUse RunUnlock(string target, ScrObjectRef opener, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunUnlock");
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, target);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Unlock) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Unlock);
        using var nested = _nesting.Enter(ScrPoint.Unlock, target);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "unlock", useSlot.Script, ScrPoint.Unlock);
        var previous = _clicked;
        _clicked = (target, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Unlock, attachee, opener, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from an unlock script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2860 (UL2): what the open attempt reads from an unlock run (<see cref="RunUnlock"/>): true when the dispatcher answered 0 ("skip default", which includes a script that runs past its last line), so the attempt answers 4 and refuses the
    /// opening; false when the object has no script at the point or the script answered "run default" (the attempt goes on to the lock test); null when the run did not finish and applied no line at its line (refused by the admission, effects the host cannot apply, an unreadable or
    /// changed file, a nested run; ARC-SCRIPT-4463: a run refused after a line applied still has its script's answer, see <see cref="AnswerStands"/>): the original has no such case, so the caller keeps the refusal it had before this point was run.
    /// </summary>
    public static bool? UnlockRefused(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) || ran.Outcome is AreaScriptedUseOutcome.Teleport ? UseStops(ran) : null;
    }

    /// <summary>
    /// ARC-MAGIC-1167 (magic audit MA-10, exe read 2026-11-13, ledger RZ1-RZ3): the raise script (attachment point 18, 0x12) of <paramref name="target"/>, a creature of the shown map that a heal with the raise bit is about to bring back:
    /// the heal applier (0x4B58C0, the call at 0x4B5A46) runs it through the script dispatcher (0x441980) after it has computed the refusal by the creature's flags and before it tests that refusal, so it runs whether the flags refuse or not. The healer
    /// (<paramref name="healer"/>, the heal record's parent; null for a heal with none) is the triggerer, the target the attachee, line 0, under <see cref="Admission"/> (the set of the other NPC point scripts); its slot is kept as map
    /// changes (<see cref="SlotProperty"/>). The record's source (a critter parent's wielded weapon, 0x4B23B0) is the extra object in the original; it is none here (the spell host knows no weapon identity, and MG36 passes the caster no weapon). The caller reads <see cref="RaiseRefuses"/>.
    /// A target that is not a row of the shown map, or has no script at the point, runs nothing (the raise goes on). The original has no guard; a script whose effects raise the same creature again reaches this call nested, so the depth is bounded
    /// (<see cref="ScrNestingPolicy.MaxDepth"/>) and a deeper call runs nothing.
    /// </summary>
    public AreaScriptedUse RunRaise(string target, ScrObjectRef? healer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunRaise");
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, target);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Raise) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Raise);
        using var nested = _nesting.Enter(ScrPoint.Raise, target);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "raise", useSlot.Script, ScrPoint.Raise);
        var previous = _clicked;
        _clicked = (target, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Raise, attachee, healer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a raise script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-MAGIC-1167 (RZ2): whether a raise run (<see cref="RunRaise"/>) refuses the raise: the dispatcher's "skip default" (return 0 of 0x441980, which the applier tests as <c>result == 0</c>, 0x4B5A4E), as for the taking-damage script
    /// (<see cref="TakingDamageVetoes"/>): a script number whose file the content lacks, a trap script and a script that runs past its last line skip the default too. A run that was not applied (refused by the admission, effects the viewer
    /// cannot apply, a teleport) refuses nothing: the raise goes on.
    /// </summary>
    public static bool RaiseRefuses(AreaScriptedUse ran) => TakingDamageVetoes(ran);

    /// <summary>
    /// ARC-DEV-260 (ledger OD4, OD6): the ordinary trap script (the use slot, point 1) of <paramref name="row"/> run by the trap trigger (0x4BCB00)
    /// with <paramref name="triggerer"/> (null: none, a ranged attack or a damage with no attacker) as the triggerer and the object as the
    /// attachee, under <see cref="Admission"/>. Unlike a use it makes no spot attempt and no trap check first. Its slot is kept as map changes
    /// (<see cref="SlotProperty"/>); a teleport is not modelled from it and leaves the run unapplied.
    /// </summary>
    public AreaScriptedUse RunTrapScript(AreaObjectRecord row, ScrObjectRef? triggerer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunTrapScript");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        var entity = EntityId(row);
        if (row.Key.RuntimeMap != _shownMap) return Early(AreaScriptedUseOutcome.Refused, "the object is not on the shown map");
        var attachee = new ScrObjectRef(_shownMap, entity);
        if (Slot(attachee, ScrPoint.Use) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        using var nested = _nesting.Enter(ScrPoint.Use, entity);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "trap", useSlot.Script, ScrPoint.Use);
        var previous = _clicked;
        _clicked = (entity, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, attachee, triggerer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a trap script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-DEV-326 (B18, ledger HK22, OH1): the examine script (attachment point 0) of <paramref name="row"/>, which the original runs
    /// whenever it describes an object (0x57CD60, the call at 0x57CD93, reached from the world's hover 0x553A70, the hotkey bar's hover
    /// 0x550150, the inventory's still pointer 0x573C74 and the barter and dialog windows; the viewer runs it from the first three) through the script dispatcher (0x441980) with the
    /// local PC as the triggerer, the object as the attachee, no extra object and line 0, for any object type. The description follows only
    /// when the answer is not "skip default" (<see cref="ExamineSkips"/>). An object with no script at the point answers "run default"
    /// without a run (0x441980 finds no attachment). The run's effects apply as a use's do, under <see cref="Admission"/>; its slot is kept
    /// as map changes (<see cref="SlotProperty"/>). A teleport is not modelled from an examine: the run stays unapplied. A run that asks for a conversation is left unapplied (ARC-SCRIPT-3914, TZ47; no installed examine script asks for one).
    /// </summary>
    public AreaScriptedUse RunExamine(AreaObjectRecord row, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunExamine");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = EntityId(row);
        var attachee = new ScrObjectRef(row.Key.RuntimeMap, entity);
        var previous = _clicked;
        _clicked = (entity, row);
        try
        {
            if (Slot(attachee, ScrPoint.Examine) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
            if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Examine);
            if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read", useSlot.Script, ScrPoint.Examine);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Examine, attachee, Pc, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from an examine script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, takesDialog: false, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-DEV-3728: the examine dispatch of <see cref="RunExamine"/> for <paramref name="row"/> with nothing applied (no effect, no slot write, no refusal record entry;
    /// a draw from the session's generator is not made, the lowest value is read and the run counts as changing something). Null where <see cref="RunExamine"/> would not dispatch (no script at the
    /// point, content unavailable). A check's own question: the original has no such step.
    /// </summary>
    public AreaExamineProbe? ProbeExamine(AreaObjectRecord row, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = EntityId(row);
        var attachee = new ScrObjectRef(row.Key.RuntimeMap, entity);
        var previous = _clicked; var probing = _probeDrew;
        _clicked = (entity, row);
        try
        {
            if (Slot(attachee, ScrPoint.Examine) is not { Script: > 0 } slot || _content is null || !_content.VerifySeen()) return null;
            _probeDrew = false;
            var run = ScrDispatcher.RunObject(new(ScrPoint.Examine, attachee, Pc, null), this, new() { Rules = Remember(rules), Admission = Admission, Record = new() });
            var skips = run.Outcome == ScrOutcome.SkipDefault && run.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth);
            return new(slot.Script, skips, run.Effects.IsEmptyBesidesLines && _probeDrew == false, _probeDrew == true);
        }
        finally { _clicked = previous; _probeDrew = probing; }
    }

    /// <summary>
    /// ARC-MAGIC-048 (E4-c, ledger CN6, CN7): the use script (attachment point 1) of <paramref name="target"/>, an object of the shown map, run through the script dispatcher (0x441980) with any triggerer (<paramref name="triggerer"/>;
    /// null: none) and any extra object (<paramref name="extra"/>), which is the seam the Use spell component (0x452ED0) needs: it passes the target in all three object pairs, so the object runs its own use script as if it had used itself. The attachee is the target,
    /// line 0, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). An object that is not a row of the shown map, or has no use slot with a script, has none (no run: the original's dispatcher finds no
    /// attachment). Not modelled: the trap preamble of the dispatcher's use point (0x4BBFE0, 0x4BBE40: a trapped target does not meet its trap here, <see cref="AreaTraps.Use"/> is the PC's) and a teleport the script asks for
    /// unless the caller takes it (<paramref name="teleportRefusal"/>; without one the run is left unapplied). One method per original address: the PC's use is <see cref="Run"/>.
    /// ARC-WORLD-1805: a caller that can queue the hero's change of place (the door's use node for the hero, ledger TT18, TT20) passes <paramref name="teleportRefusal"/>, which names why it cannot take the asked teleport (or null);
    /// a run that asked for one applied returns <see cref="AreaScriptedUseOutcome.Teleport"/> with it, for the caller to queue (the original's action only records the request, 0x447220 case 0x2C → 0x4D3380).
    /// </summary>
    public AreaScriptedUse RunUseScript(string target, ScrObjectRef? triggerer, ScrObjectRef? extra, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunUseScript");
        ArgumentNullException.ThrowIfNull(target); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, target);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Use) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Use);
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read", useSlot.Script, ScrPoint.Use);
        var previous = _clicked;
        _clicked = (target, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, attachee, triggerer, extra), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, teleportRefusal ?? (_ => "a teleport from a use component's script is not modelled"), writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-WORLD-1668 (ledger TT18, 0x428A10 → 0x441980 point 1): whether the use script a door's use node ran (<see cref="RunUseScript"/>, the opener as the triggerer and the extra object) stops the use: the dispatcher's answer 0, "skip default",
    /// which includes a script that runs past its last line. A run that was not applied (refused by the admission, effects the viewer cannot apply, an unreadable or changed file, a requested teleport the caller could not take), an object with no use script and a native trap script the trap code left unmet stop nothing:
    /// the use goes on (the original's node returns 1 for no attachment: 0x441980 answers 1). ARC-WORLD-1805: a run that asked for a teleport the caller took (<see cref="AreaScriptedUseOutcome.Teleport"/>) answers as its script does: the teleport is only a request
    /// the script recorded (0x4D3380), so "run default" lets the door open first and "skip default" keeps it shut, the request standing either way.
    /// ARC-SCRIPT-4370 (IAD4): a run refused after some of its lines applied at their line keeps those effects; "not applied" here means the answer is not read, not that nothing changed.
    /// </summary>
    public static bool UseStops(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // The dispatcher's stop at a native trap script (30000..30007) is no answer of a script: the trap code runs those, and a trap whose meeting could not be made here (no cast host, a critter the host cannot apply
        // it for) was left unmet, so the use goes on as before and the door opens (a divergence: the original fires and, for a self-removing trap, consumes it).
        return (AnswerStands(ran) || ran.Outcome is AreaScriptedUseOutcome.Teleport) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault && run.Stop != ScrStop.TrapScript;
    }

    /// <summary>
    /// ARC-SCRIPT-2789: whether the reading of a written item goes on after its use script's run (<see cref="RunItemUse"/>). The original has no refused run: its interpreter runs every script to an end (the dispatcher answers 0 "skip default" or 1 "run default", ledger IU rows) and the
    /// reading (item use) goes on unless the answer is 0, so a script this host refuses (a command outside the set, a question it cannot answer, a script file it cannot read) is only a gap of the model, never the original's stop. A refused run applied nothing at the finish (ARC-SCRIPT-4372, IAD4: the lines it applied at their line before the refusal stay applied),
    /// so the reading goes on without its other effects (as a door's use and a bed's rest hook go on, <see cref="UseStops"/>, <see cref="AreaBedAnswer.NotModelled"/>); a run that applied goes on with run default and stops with skip default. Effects the host rejected
    /// (<see cref="AreaScriptedUseOutcome.EffectsRejected"/>) after a line applied at its line (ARC-SCRIPT-4463, <see cref="AnswerStands"/>) answers as its script does; without such a line, for a changed script file and for a refused teleport (the run wanted the hero elsewhere, as <see cref="NpcItemUseGoesOn"/>) the reading stays stopped as before: part of the run is known to have been wanted.
    /// </summary>
    public static bool ReadingGoesOn(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // a refused teleport keeps the reading stopped, as NpcItemUseGoesOn does (ARC-SCRIPT-4372): the run wanted the hero elsewhere
        if (ran.Outcome == AreaScriptedUseOutcome.TeleportRefused) return false;
        return ran.Outcome is AreaScriptedUseOutcome.Teleport || AnswerStands(ran) ? ran.Run?.Outcome != ScrOutcome.SkipDefault : ran.Outcome == AreaScriptedUseOutcome.Refused;
    }

    /// <summary>ARC-DEV-326: whether an examine run (<see cref="RunExamine"/>) leaves the object without a description: the dispatcher's
    /// "skip default" (return 0 of 0x441980, 0x57CD9B), which includes a script that runs past its last line. A run that was not applied
    /// (refused, effects the viewer cannot apply, an unreadable or changed file, a requested teleport) or an object with no
    /// script describes as before: the viewer shows the description of an object it cannot examine.</summary>
    public static bool ExamineSkips(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault;
    }

    /// <summary>
    /// ARC-SCRIPT-020: an item's use script (point 1, item use 0x462CC0; ledger IU rows) with the PC as the user and no target, before
    /// the use goes on: the run's outcome decides (run default lets the use go on, skip default stops it). The item is a row of a
    /// loaded map's inventory (<see cref="AreaInventoryMap"/>), named by its origin map and entity; its use slot is kept as map
    /// changes there. ARC-SCRIPT-3602 (TT20): a teleport of the hero is checked before anything applies (<see cref="AreaScriptWorld.HeroTeleportRefusal"/>; a refused one, or a host without the seams, leaves the teleport refused and unqueued, <see cref="AreaScriptedUseOutcome.TeleportRefused"/>; the lines before it stay applied, IAD4) and, once the run applied, queued by the host itself (<see cref="AreaScriptWorld.RequestHeroTeleport"/>; the outcome is <see cref="AreaScriptedUseOutcome.Teleport"/> and the caller queues nothing); the script only records the request, so the use goes on as its answer says. ARC-SCRIPT-1481 (IU2): with a <paramref name="target"/> entity (the PC's, or an NPC of the shown map) that object is the use's target too (the extra object: a right click and the use icon with Shift
    /// target the hero, the item cursor a critter; the food use script 30282 heals its extra object).
    /// </summary>
    public AreaScriptedUse RunItemUse(int originMap, string entity, ScrRuleProfile rules, string? target = null, ScrObjectRef? user = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunItemUse");
        ArgumentNullException.ThrowIfNull(entity); ArgumentNullException.ThrowIfNull(rules);
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        // ARC-SCRIPT-1594 (VT8): a made item or one of the starting kit owns no object row and no origin map; it is named by the shown map.
        var item = new ScrObjectRef(originMap, entity);
        if (Row(item) is null && IsPrototypeItem(new ScrObjectRef(_shownMap, entity))) item = new ScrObjectRef(_shownMap, entity);
        // ARC-SCRIPT-1590 (IU2): an NPC of the shown map that eats or drinks is the user, the triggerer of the script, and its own list loses the item the script destroys.
        if (user is { } npc && !IsPc(npc) && (npc.Map != _shownMap || Row(npc) is not { Type: NpcType })) return Early(AreaScriptedUseOutcome.Refused, "the user is not an NPC of the shown map");
        _itemUse = item;
        _itemUser = user is { } holder && !IsPc(holder) ? holder : null;
        var usedBefore = _usedItem;
        var keptBefore = _destroyedUseComplexity; // ARC-DEV-1591: the kept complexity lives for this run only (a nested use run restores the outer one's)
        _usedItem = item;
        try
        {
            if (Row(item) is null && !IsPrototypeItem(item)) return Early(AreaScriptedUseOutcome.Refused, "the item is not a row of a loaded map");
            var run = ScrDispatcher.RunObject(new(ScrPoint.Use, item, _itemUser ?? Pc, target is null ? null : target == AreaScriptHost.PcCode ? Pc : new ScrObjectRef(_shownMap, target)), this, ObjectImmediateRun(rules, out var scope, item));
            var finished = Finish(run, HeroOnlyTeleportRefusal, writeback => WriteObjectSlot(writeback, item), item, takesDialog: false, immediate: scope);
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } asked }) _world!.RequestHeroTeleport!(asked);
            return finished;
        }
        finally { _itemUse = null; _itemUser = null; _usedItem = usedBefore; _destroyedUseComplexity = keptBefore; }
    }

    /// <summary>
    /// ARC-SCRIPT-3645 (slice 2o of epic #3523, ledger SS2): runs slide script <paramref name="script"/> for <see cref="AreaSlideScripts"/> — an event holding only the script number, no attachee or triggerer — against this host's
    /// answers, and checks and applies its effects as a use run's. The queued slides are the caller's, from the result's run. A teleport of the hero is recorded after the run applied (TT20). A result without a run did not dispatch.
    /// </summary>
    internal AreaScriptedUse RunSlideScript(int script, ScrAdmissionSet admission)
    {
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        if (!_content.VerifySeen()) return Early(AreaScriptedUseOutcome.ContentUnavailable, "a script or dialog file changed since it was first read");
        var scope = new ImmediateScope(_removalMessages.Count);
        var run = ScrDispatcher.RunCall(new ScrCallEvent(script, 0, null, null), this, ImmediateRun(_session.Rules.Scripts, scope, admission));
        var finished = Finish(run, teleport => ItemTeleportRefusal([teleport]), _ => true, takesSlides: true, immediate: scope);
        if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
        return finished;
    }

    // ARC-SCRIPT-3602, ARC-SCRIPT-4275: why the hero's teleport of an item's use run or of a bust run cannot be queued, or null.
    private string? HeroOnlyTeleportRefusal(ScrTeleport teleport) =>
        _world?.HeroTeleportRefusal is { } hero && _world.RequestHeroTeleport is not null ? hero(teleport) : "a teleport of the hero is not modelled here";

    /// <summary>
    /// ARC-SCRIPT-1590, ARC-SCRIPT-3602: whether the use of an item an NPC holds goes on after its use script's run (<see cref="RunItemUse"/>): an applied run (with or without the hero's teleport) goes on with run default only; a refused hero teleport
    /// leaves the use undone; any other refused or unapplied run is a gap of the model, so the use goes on as without a script.
    /// </summary>
    public static bool NpcItemUseGoesOn(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return ran.Outcome switch
        {
            AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport => ran.Run?.Outcome == ScrOutcome.RunDefault,
            AreaScriptedUseOutcome.TeleportRefused => false,
            // ARC-SCRIPT-4372 (IAD4, review F1): a refused run that applied lines at their line has done part of the use already (a heal, the item's own destroy): the default use goes on only as the script's own answer says.
            _ when ran.AppliedAtLine => ran.Run?.Outcome == ScrOutcome.RunDefault,
            _ => true,
        };
    }

    /// <summary>
    /// ARC-SCRIPT-017: runs a tile script (the PC entered its tile) or a sector script (the PC entered its sector) of the
    /// shown map, from line 0 as a use with the PC as the triggerer and no attachee, and applies its effects as
    /// <see cref="Run"/> does. A changed slot is written back as map changes on its sector; the dispatcher discards a tile
    /// script's changes under the original's rule (ledger X3). ARC-SCRIPT-046: a tile script runs for an NPC of the shown map that
    /// entered its tile as well (<paramref name="triggerer"/>; ledger TR3: for a PC or an NPC), and a dialog action of the run is
    /// handed to the caller (<see cref="AreaScriptedUse.Dialog"/>, set <see cref="Admission"/>).
    /// </summary>
    public AreaScriptedUse RunPlaced(MapPlacedScript placed, ScrRuleProfile rules, Func<ScrTeleport, string?>? teleportRefusal = null, ScrObjectRef? triggerer = null)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunPlaced");
        ArgumentNullException.ThrowIfNull(placed); ArgumentNullException.ThrowIfNull(rules);
        if (placed.Trigger is not (MapTransitionTrigger.TileEntry or MapTransitionTrigger.SectorEntry)) throw new ArgumentException("Not a tile or sector script.", nameof(placed));
        // The original runs a sector script for the PC only.
        if (triggerer is not null && placed.Trigger != MapTransitionTrigger.TileEntry) throw new ArgumentException("A sector script runs for the PC only.", nameof(triggerer));
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        // ARC-DEV-328: the original keeps one object wherever it stands (FM1), so a companion carried here runs the tile's script as any NPC does; it is named by
        // its home map, and the viewer's live cell for it (<see cref="AreaScriptWorld.CritterCell"/>) says it stands here.
        if (triggerer is { } npc)
        {
            var row = Row(npc);
            // ARC-SCRIPT-2788: the refusal names the clause that failed (the row, its type, or the map the NPC stands on).
            if (row is null) return Early(AreaScriptedUseOutcome.Refused, $"the triggerer {npc.Code} of map {npc.Map} has no object row the host reads");
            if (row.Type != NpcType) return Early(AreaScriptedUseOutcome.Refused, $"the triggerer {npc.Code} is not an NPC (object type {row.Type})");
            if (npc.Map != _shownMap && _world?.CritterCell?.Invoke(npc) is null)
                return Early(AreaScriptedUseOutcome.Refused, $"the triggerer {npc.Code} of map {npc.Map} does not stand on the shown map {_shownMap}");
        }
        // A step runs often: unlike a click it checks only the files this run reads (the check after the run), not every
        // file seen so far.
        var slot = PlacedSlot(placed);
        var scope = new ImmediateScope(_removalMessages.Count);
        var options = ImmediateRun(rules, scope);
        var run = placed.Trigger == MapTransitionTrigger.TileEntry
            ? ScrDispatcher.RunTile(new(slot, triggerer ?? Pc), this, options)
            : ScrDispatcher.RunSector(new(slot, Pc), this, options);
        var source = placed.Trigger == MapTransitionTrigger.TileEntry ? ScrSource.Tile : ScrSource.Sector;
        return Finish(run, teleportRefusal, writeback => WritePlacedSlot(writeback, placed, source), immediate: scope);
    }

    /// <summary>
    /// ARC-WORLD-2038 (ledger TT20): why a script's teleport of an object other than the hero cannot be recorded as the NPC request (<see cref="AreaScriptWorld.RequestNpcTeleport"/>), or null: no world seam, an object that is no NPC of the shown map,
    /// the AI host's own refusal (a follower, a cell it does not hold on the shown map, a map the viewer does not list; a destination on another map is ARC-WORLD-2039: only the NPC's record moves, FM1). The use host's finish and the talk and call host's apply (<see cref="AreaScriptHost.Apply"/>) both ask it before anything applies.
    /// </summary>
    public string? NpcTeleportRefusedBecause(ScrTeleport other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (_world?.NpcTeleportRefusal is not { } npcRefusal || _world.RequestNpcTeleport is null) return $"a teleport of {other.Object.Code} is not modelled";
        if (!StandsHere(other.Object)) return $"a teleport of {other.Object.Code}, which is no NPC of the shown map, is not modelled";
        return npcRefusal(other);
    }

    /// <summary>ARC-WORLD-2038 (TT20): records a script's teleport of an NPC in the session's one change-of-place slot (the object moves at the next ping), after <see cref="NpcTeleportRefusedBecause"/> answered null and the run applied.</summary>
    public void RequestNpcTeleport(ScrTeleport teleport) => _world!.RequestNpcTeleport!(teleport);

    /// <summary>ARC-SCRIPT-3555: a use that ended before any dispatch (no content, a changed file, an object off the shown map, a nesting guard): the host's own rejection, noted with its reason, and (ARC-SCRIPT-3559) the slot's script and point where the entry read the slot first (0 and none where unknown).</summary>
    private static AreaScriptedUse Early(AreaScriptedUseOutcome outcome, string detail, int script = 0, int? point = null)
    {
        ScrRefusalRecord.Shared.RejectEffects(script, point, ScrRefusalRecord.CurrentHost, detail);
        return new(outcome, null, [], null, detail);
    }
}
