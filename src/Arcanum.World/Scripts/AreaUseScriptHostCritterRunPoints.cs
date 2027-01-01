// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// ARC-WORLD-114: an NPC's first-heartbeat (10) or heartbeat (19) script, which the AI tick runs with the NPC as the attachee and
    /// the triggerer (0x4AD200), under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>).
    /// Its toggle state switches an NPC of the shown map off and back on (<see cref="OffProperty"/>), its kill goes to the world's
    /// <see cref="AreaScriptWorld.Kill"/>; either for another object leaves the run
    /// unapplied. The caller reads the outcome: anything but "run default" stops the tick's pass.
    /// </summary>
    public AreaScriptedUse RunHeartbeat(AreaObjectRecord row, int point, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunHeartbeat");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat)) throw new ArgumentOutOfRangeException(nameof(point), "Not a heartbeat point.");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content");
        // A tick runs often: as for a step, only the files this run reads are checked (after the run, in Finish).
        var entity = EntityId(row);
        if (!StandsOnShownMap(row, entity) || row.Type != NpcType) return Early(AreaScriptedUseOutcome.Refused, "not an NPC of the shown map");
        _clicked = (entity, row);
        try
        {
            var npc = new ScrObjectRef(_shownMap, entity);
            var scope = new ImmediateScope(_removalMessages.Count);
            var run = ScrDispatcher.RunObject(new(point, npc, npc, null), this, ImmediateRun(rules, scope));
            return Finish(run, _ => "a teleport from a heartbeat script is not modelled", writeback => WriteObjectSlot(writeback, npc), npc, immediate: scope);
        }
        finally { _clicked = null; }
    }

    /// <summary>
    /// ARC-AI-2821 (ledger TQ14; exe 0x4AE120, the call 0x441980(candidate, npc, none, 22)): the will-KOS script (attachment point 22) of <paramref name="row"/>, the NPC that decides, run with <paramref name="candidate"/> as the triggerer, no extra object
    /// and line 0, after the target validity test and before the rest of the kill-on-sight rule, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). The answer 0 ("skip default") vetoes the
    /// kill-on-sight (<see cref="WillKosVetoes"/>); anything else lets the evaluation go on. A refused or unapplied run, an NPC with no script at the point, and an NPC of another map veto nothing.
    /// </summary>
    public AreaScriptedUse RunWillKos(AreaObjectRecord row, ScrObjectRef candidate, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunWillKos");
        ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(rules);
        var entity = EntityId(row);
        if (!StandsOnShownMap(row, entity) || row.Type != NpcType) return Early(AreaScriptedUseOutcome.Refused, "not an NPC of the shown map");
        var attachee = new ScrObjectRef(_shownMap, entity);
        if (Slot(attachee, ScrPoint.WillKos) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.WillKos);
        var previous = _clicked;
        _clicked = (entity, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.WillKos, attachee, candidate, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a will-KOS script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>ARC-AI-2821: whether a will-KOS run (<see cref="RunWillKos"/>) vetoes the kill-on-sight: the dispatcher's "skip default" (return 0 of 0x441980; a script that runs past its last line ends the same way), but not a script file that cannot be opened (run default). A run that was not applied cancels nothing.</summary>
    public static bool WillKosVetoes(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        // A script file that cannot be opened answers 1 ("run default") in the interpreter 0x4449B0 (the result local of 0x4449B0 is set to 1 when the file open fails), so a missing or unreadable file vetoes nothing, unlike the dispatcher's own skip default for it elsewhere.
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault && run.Stop is not (ScrStop.MissingScript or ScrStop.UnreadableScript);
    }

    // ARC-DEV-254 (GT198): the original's guard (global 0x5FC26C) is set around the point-0x17 script call only; a damage dealt while it runs skips the script.
    /// <summary>
    /// ARC-DEV-254 (MIG13 S14j, GT198–GT203): the taking-damage script (attachment point 0x17, 23) of <paramref name="victim"/>, an object of the shown map (any type: the original runs it for portals, containers, scenery and items too), run by the
    /// damage apply 0x4B4390 before the destroyed, invulnerable and wall gates and before the resistance step. The triggerer is the damage's attacker (<paramref name="attacker"/>, null for a damage without one: a script's own damage,
    /// the null handle), the extra object none, line 0, under <see cref="Admission"/> (ARC-SCRIPT-2513: the heartbeat set plus play script eye candy and destroy); its slot is kept as map changes (<see cref="SlotProperty"/>). A nested damage dealt while the script runs (the guard, which brackets the script
    /// call only) skips it: no run. The caller reads <see cref="TakingDamageVetoes"/>. An object that is not a row of the shown map, or has no slot at the point, has no script (the step goes on).
    /// </summary>
    public AreaScriptedUse RunTakingDamage(string victim, ScrObjectRef? attacker, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunTakingDamage");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        if (_nesting.IsRunning(ScrPoint.TakingDamage)) return NestingBlocked(ScrNestingVerdict.DamageGuard, "taking-damage", 0, ScrPoint.TakingDamage);
        var attachee = new ScrObjectRef(_shownMap, victim);
        // A critter its own transform destroyed is asked again by the next damage of the blow (Original).
        if ((Row(attachee) ?? Gone(attachee)?.Row) is not { } row || SlotOf(row, attachee, ScrPoint.TakingDamage) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.TakingDamage);
        using var nested = _nesting.Enter(ScrPoint.TakingDamage, victim);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "taking-damage", useSlot.Script, ScrPoint.TakingDamage);
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.TakingDamage, attachee, attacker, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a taking-damage script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-1483 (exe read 2026-11-13, ledger CP1–CP5): the combat-point script <paramref name="point"/> of <paramref name="attachee"/>, which the original's hit step runs once the hit is decided and before the damage step (0x4B3770 for a swing or an
    /// arrow's strike: the calls at 0x4B37A3, 0x4B37CD and 0x4B37FC; 0x4B2F60 for a projectile's strike: 0x4B2F90, 0x4B2FD4, 0x4B3003; both through 0x441980, whose answer these call sites ignore). The three points: the hit script (7) of the attack
    /// context's weapon (the weapon item, nothing for bare hands) with the attacker as the triggerer and the victim as the extra object; the critical-hit script (34) of the same weapon, for a critical hit, with the same objects; and the critter-hits
    /// script (26) of the attacker with the victim as the triggerer and no extra object. The attachee is a row of the shown map (an NPC, or an item an NPC holds or lies there) or, for a carried item, a row the item host reads by identity
    /// (<see cref="OtherMapRow"/>, as <see cref="RunItemUse"/> does); an object with no slot at the point has no script (<see cref="AreaScriptedUseOutcome.NoTeleport"/> with no run). Under <see cref="Admission"/>; the slot is kept as map
    /// changes. A teleport and a conversation are not modelled from a hit and refuse the run at their line (the lines before it stay applied, IAD4); no answer cancels the hit.
    /// ARC-COMBAT-1719 (0x4B2870, ledger PF9, PS5): the same call serves the two ends of a projectile's flight, where the original runs the weapon's hit script (7, and 34 for a critical weapon) at the destination of a shot with no target
    /// and its miss script (8, and 35) at the range end, with the shooter as the triggerer and the shot's target (none for a scattered throw) as the extra object.
    /// </summary>
    public AreaScriptedUse RunCombatPoint(int point, ScrObjectRef attachee, ScrObjectRef? triggerer, ScrObjectRef? extra, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunCombatPoint");
        ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.Hit or ScrPoint.CritterHits or ScrPoint.CriticalHit or ScrPoint.Miss or ScrPoint.CriticalMiss or ScrPoint.Drop)) throw new ArgumentOutOfRangeException(nameof(point), "Not a combat point.");
        var (previousItem, previousUser) = (_itemUse, _itemUser);
        // An item the host was not given a map of is read by identity, as an item's use is; every other object is a row of a loaded map.
        _itemUse = attachee;
        // ARC-SCRIPT-4382: the user of an outer item use is no part of this run (a nested drop or hit run that destroys its own item removes it from its own holder).
        _itemUser = null;
        try
        {
            if (Row(attachee) is not { } row || Slot(attachee, point) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
            if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, point);
            var previous = _clicked;
            _clicked = (attachee.Code, row);
            try
            {
                var run = ScrDispatcher.RunObject(new(point, attachee, triggerer, extra), this, ObjectImmediateRun(rules, out var scope, attachee));
                return Finish(run, _ => "a teleport from a combat-point script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
            }
            finally { _clicked = previous; }
        }
        finally { (_itemUse, _itemUser) = (previousItem, previousUser); }
    }

    /// <summary>The object type of an armour piece (armour, shields, helmets, gauntlets, boots, rings and medallions), which the damage apply's armour loop asks (0x4B47F8: type 7).</summary>
    private const int ArmourType = 7;

    /// <summary>
    /// ARC-SCRIPT-2828 (0x4B4390, the loop at 0x4B47F8, GT201; ledger TQ23): the critical-hit script (point 34) of each armour piece <paramref name="worn"/> (an entity of the victim's wear slots 1000–1008, in slot order; an item of another
    /// type, a weapon or a generic item, runs none) for a critical damage step on a living critter: the attacker is the triggerer, <paramref name="victim"/> (the one who takes the damage: the attacker itself on a critical self-hit) the extra
    /// object, line 0, through <see cref="RunCombatPoint"/> (its set, its slot kept as map changes); the answers are ignored. A piece the host cannot read (no row) or with no script at the point runs nothing. Returns the runs, one per piece
    /// that was asked, in order.
    /// </summary>
    public IReadOnlyList<AreaScriptedUse> RunArmourCritical(IReadOnlyList<ScrObjectRef> worn, ScrObjectRef attacker, ScrObjectRef victim, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(worn); ArgumentNullException.ThrowIfNull(rules);
        var runs = new List<AreaScriptedUse>(worn.Count);
        foreach (var piece in worn)
        {
            // An item the host was not given a map of is read by identity, as its use is (the type is the row's).
            var previous = _itemUse;
            _itemUse = piece;
            bool armour;
            try { armour = Row(piece)?.Type == ArmourType; }
            finally { _itemUse = previous; }
            if (armour) runs.Add(RunCombatPoint(ScrPoint.CriticalHit, piece, attacker, victim, rules));
        }
        return runs;
    }

    /// <summary>
    /// ARC-WORLD-1160 (E3-a; 0x57BAC0, 0x4411C0, ledger SWB8): the leader-sleeping script (attachment point 29) of <paramref name="follower"/>, an NPC of the shown map that leads the hero's rest: the rest's option click runs it for
    /// every direct follower of the sleeper with the hero as the triggerer and the follower as the attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>).
    /// The answer decides nothing (the click goes on whatever it says). A follower that is not a row of the shown map, or has no script at the point, runs nothing.
    /// </summary>
    [OriginalFunction(0x57BAC0, OriginalFunctionScope.Partial)]
    public AreaScriptedUse RunLeaderSleeping(string follower, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunLeaderSleeping");
        ArgumentNullException.ThrowIfNull(follower); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, follower);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.LeaderSleeping) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.LeaderSleeping);
        var previous = _clicked;
        _clicked = (follower, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.LeaderSleeping, attachee, Pc, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a leader-sleeping script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-DEV-312 (exe read 2026-11-10, ledger DY1–DY3): the dying script (attachment point 12) of <paramref name="victim"/>, a creature of the shown map whose hit points the damage or kill has just written, which the kill (0x45DA20)
    /// runs through the script dispatcher (0x441980, 0x45DA57) before any death processing: the killer (<paramref name="killer"/>, null for a death with no source: a script's kill or damage, a map fire's burn) as the triggerer, the victim as the
    /// attachee, no extra object, line 0, under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>). The caller reads <see cref="DyingStops"/>. The hero's teleport is queued as the other points' is (<see cref="AreaScriptWorld.RequestHeroTeleport"/>, ledger R6932-1). A victim that is not a row of the shown map,
    /// or has no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunDying(string victim, ScrObjectRef? killer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunDying");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, victim);
        if (Row(attachee) is not { } row || ScrDispatcher.SlotOf(this, attachee, ScrPoint.Dying, rules) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Dying);
        using var nested = _nesting.Enter(ScrPoint.Dying, victim);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "dying", useSlot.Script, ScrPoint.Dying);
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Dying, attachee, killer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            // The teleport is only a request the script records (TT20); the kill goes on after it and the next ping makes the change of map (ledger R6932-1).
            var finished = Finish(run, HeroOnlyTeleportRefusal, writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
            return finished;
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-AI-1530 (exe read 2026-11-13, ledger VB2-6): the enter-combat (13, 0x4AAE29) or exit-combat (14, 0x4AAF32) script of <paramref name="npc"/>, an NPC of the shown map, which the danger setter 0x4AABE0 runs through the script
    /// dispatcher (0x441980) when the NPC starts or stops fighting: the setter's target (<paramref name="triggerer"/>, none for an exit with no target) as the triggerer, the NPC as the attachee, no extra object, line 0, under
    /// <see cref="Admission"/> (the set of the other NPC death and combat scripts); its slot is kept as map changes (<see cref="SlotProperty"/>). The setter ignores the answer. An NPC that is not a row of the shown map, or has
    /// no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunDangerPoint(int point, string npc, ScrObjectRef? triggerer, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunDangerPoint");
        ArgumentNullException.ThrowIfNull(npc); ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.EnterCombat or ScrPoint.ExitCombat)) throw new ArgumentOutOfRangeException(nameof(point), "Not an enter-combat or exit-combat point.");
        var attachee = new ScrObjectRef(_shownMap, npc);
        if (Row(attachee) is not { } row || Slot(attachee, point) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, point);
        // ARC-AI-1634: a danger setter reached while another danger script of this host is being applied (the script's stop attacking or set-state effect, which the session commits while the outer run's effects are still
        // being applied) runs its script nested, as the original's does (the setter has no guard: the state bits written before the script keep a call from entering twice); the run is counted.
        var inDanger = _nesting.IsRunning(ScrPoint.EnterCombat) || _nesting.IsRunning(ScrPoint.ExitCombat);
        using var nested = _nesting.Enter(point, npc);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "danger", useSlot.Script, point);
        if (inDanger) NestedDangerRuns++;
        var previous = _clicked;
        _clicked = (npc, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(point, attachee, triggerer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a danger-point script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2820 (TQ12, exe read 2026-11-19): the start-combat (15) or end-combat (16) script of <paramref name="npc"/>, an NPC of the shown map, through the script dispatcher (0x441980) at the two places the original calls it: the AI gate 0x4A8570 (16 in real
    /// time only, then 15, on every AI pass of an NPC in combat mode; the NPC's danger source as the triggerer, none without one) and the turn-based subturn end 0x4B7630 (16 for the outgoing non-PC actor, the actor as the triggerer too). The NPC is the attachee, no extra object,
    /// line 0, under <see cref="Admission"/> (the set of the other NPC combat scripts); its slot is kept as map changes (<see cref="SlotProperty"/>). Both callers ignore the answer. An NPC that is not a row of the shown map, or has no script at the point, runs nothing.
    /// The original has no guard; a script whose effects reach the same pass again runs nested, so the depth is bounded (<see cref="ScrNestingPolicy"/>).
    /// </summary>
    public AreaScriptedUse RunCombatPassPoint(int point, string npc, ScrObjectRef? triggerer, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(npc); ArgumentNullException.ThrowIfNull(rules);
        if (point is not (ScrPoint.StartCombat or ScrPoint.EndCombat)) throw new ArgumentOutOfRangeException(nameof(point), "Not a start-combat or end-combat point.");
        var attachee = new ScrObjectRef(_shownMap, npc);
        // ARC-SCRIPT-2852: the slot test is the pass's one early-out (it runs on every AI pass of an NPC in combat mode), so it comes before the refusal record opens.
        if (Row(attachee) is not { } row || Slot(attachee, point) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        using var _host = ScrRefusalRecord.ForHost("use-script RunCombatPassPoint");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, point);
        using var nested = _nesting.Enter(point, npc);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "combat pass", useSlot.Script, point);
        var previous = _clicked;
        _clicked = (npc, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(point, attachee, triggerer, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a combat pass script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2859 (TQ25, exe read 2026-11-19, LK1-LK3): the leader-killing script (attachment point 20, 0x14) of <paramref name="follower"/>, a direct follower of the killer's PC leader, which the kill step (0x45DA20, the loop after the
    /// experience award, the alignment step and the kill log) runs through the script dispatcher (0x441980) when an NPC dies: the dead NPC (<paramref name="victim"/>) as the triggerer, the follower as the attachee, the PC leader
    /// (<paramref name="leader"/>) as the extra object, line 0, under <see cref="Admission"/> (the set of the other NPC point scripts); its slot is kept as map changes (<see cref="SlotProperty"/>). The kill step ignores the
    /// answer. A follower that is not a row of the shown map, or has no script at the point, runs nothing. The original has no guard; a script whose effects kill another NPC reaches the loop again nested, so the depth is bounded
    /// (<see cref="ScrNestingPolicy.MaxDepth"/>).
    /// </summary>
    public AreaScriptedUse RunLeaderKilling(string follower, string victim, ScrObjectRef leader, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunLeaderKilling");
        ArgumentNullException.ThrowIfNull(follower); ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, follower);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.LeaderKilling) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.LeaderKilling);
        using var nested = _nesting.Enter(ScrPoint.LeaderKilling, follower);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "leader-killing", useSlot.Script, ScrPoint.LeaderKilling);
        var previous = _clicked;
        _clicked = (follower, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.LeaderKilling, attachee, new ScrObjectRef(_shownMap, victim), leader), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a leader-killing script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    // ARC-SCRIPT-3529: the one nesting policy of the triggered scripts this host runs (ledger NSC9).
    private readonly ScrNestingPolicy _nesting = new();

    private AreaScriptedUse NestingBlocked(ScrNestingVerdict verdict, string kind, int script, int point) => verdict switch
    {
        ScrNestingVerdict.DamageGuard => new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "nested damage: the guard skips the script"),
        ScrNestingVerdict.SameObject => Early(AreaScriptedUseOutcome.Refused, $"this object's {kind} script is already running: it does not run again inside itself", script, point),
        _ => Early(AreaScriptedUseOutcome.Refused, $"nested {kind} scripts: the depth bound {ScrNestingPolicy.MaxDepth} is reached", script, point),
    };

    /// <summary>ARC-AI-1634: how many danger-script runs of this host began while another was being applied (the logged nested runs of <see cref="RunDangerPoint"/>).</summary>
    public int NestedDangerRuns { get; private set; }

    /// <summary>
    /// ARC-DEV-312 (DY2): whether a dying run (<see cref="RunDying"/>) stops the death processing: the dispatcher's "skip default" (return 0 of 0x441980 ends the kill at 0x45DA61), which a script that runs past its last line
    /// also returns. A run that was not applied (refused by the admission, effects the viewer cannot apply, an unreadable or changed file) stops nothing: the death goes on.
    /// </summary>
    public static bool DyingStops(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault;
    }

    /// <summary>
    /// ARC-SCRIPT-4378, ARC-SCRIPT-4463 (ledger IAD4, IAT28, IAT33): whether the answer of the run (0 skip default, 1 run default) is read at all. A run the host applied (NoTeleport, or Teleport: the hero's request is recorded, ledger R6932-1) answers; so does a run refused at a later line after earlier lines applied at their line:
    /// the original has no refusal (the interpreter applies every line live and the dispatcher returns what it answered, ledger IAT26), so what the applied lines did stands and the answer with it. A run refused before anything applied has no answer to read; neither has a run a call ended (an unreadable callee, the call bound): the original skips such a callee and goes on (IAT26), so the SkipDefault our interpreter fills in at the stop is no answer of the script.
    /// </summary>
    public static bool AnswerStands(AreaScriptedUse ran) =>
        ran.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport
        || ran.AppliedAtLine && (ran.Outcome is AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.TeleportRefused || ran.Outcome is AreaScriptedUseOutcome.Refused && ran.Run is { } run && run.Stop is not (ScrStop.UnreadableScript or ScrStop.CallDepth));

    /// <summary>ARC-TECHNOLOGY-1760: the script reference of an object of the shown map by its script entity (<see cref="EntityId"/>), as a BUST breaker.</summary>
    public ScrObjectRef ObjectRef(string entity) => new(_shownMap, entity);

    /// <summary>ARC-SCRIPT-4265 (OD15): a break's breaker by its entity as a BUST triggerer: the hero (<see cref="SessionEventKinds.PlayerEntity"/>) is <see cref="Pc"/>, any other an object of the shown map.</summary>
    public ScrObjectRef BreakerRef(string entity) => entity == SessionEventKinds.PlayerEntity ? Pc : ObjectRef(entity);

    /// <summary>
    /// ARC-DEV-254 (GT199): whether a taking-damage run (<see cref="RunTakingDamage"/>) cancels the damage: the dispatcher's "skip default" (return 0 of 0x441980; a script that runs past its last line ends the same way). A script number whose file the content lacks, a trap script and a script that runs past its last line skip the default, as
    /// the original does (GT199). A run that was not applied (refused by the admission, effects the viewer cannot apply, an unreadable or changed file, a requested teleport) cancels nothing: the damage goes on. A dialog the script asks for is not started.
    /// </summary>
    public static bool TakingDamageVetoes(AreaScriptedUse ran)
    {
        ArgumentNullException.ThrowIfNull(ran);
        return AnswerStands(ran) && ran.Run is { } run && run.Outcome == ScrOutcome.SkipDefault;
    }

    /// <summary>
    /// ARC-SCRIPT-3941 (ledger TZ51; 0x4B4390): whether the damage step the taking-damage run <paramref name="ran"/> of <paramref name="victim"/> was asked for is lost: the script skipped the default (<see cref="TakingDamageVetoes"/>), or it destroyed the
    /// victim (a transform), after which the damage apply returns on the destroyed flag, whatever the script returned.
    /// </summary>
    public bool TakingDamageStops(AreaScriptedUse ran, string victim) => TakingDamageVetoes(ran) || ran.Run is not null && DestroyedHere(victim);
}
