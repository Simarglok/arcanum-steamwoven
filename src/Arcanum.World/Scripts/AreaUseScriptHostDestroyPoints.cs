// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// ARC-DEV-260 (ledger OD4, OD15): the BUST script (attachment point 30) of <paramref name="victim"/>, an object of the shown map, which the break
    /// (0x43F1C0) runs through the script dispatcher (0x441980) with <paramref name="breaker"/> as the triggerer (null: a break with no attacker,
    /// the null handle), the object as the attachee and no extra object, under <see cref="Admission"/>. The break ignores the answer, so
    /// the caller reads nothing from it; its slot is kept as map changes (<see cref="SlotProperty"/>). An object that is not a row of the shown
    /// map, or has no script at the point, runs nothing. ARC-SCRIPT-4275 (BTP2): a teleport of the hero is checked before anything applies
    /// (<see cref="AreaScriptWorld.HeroTeleportRefusal"/>; a refused one, or a host without the seams, leaves the teleport unrequested; ARC-SCRIPT-4371: the lines before it stay applied at their lines, IAD4) and queued after it;
    /// an NPC's is the request <see cref="NpcTeleportRefusedBecause"/> admits, as in every run of this host.
    /// </summary>
    public AreaScriptedUse RunBust(string victim, ScrObjectRef? breaker, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunBust");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, victim);
        // ARC-SCRIPT-4206: an item carried here from another map has no row of the shown map: its origin map's row stands for the run's length (as the item destroy gate reads it).
        if ((Row(attachee) ?? CarriedItemRow(attachee)) is not { } row) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            if (Slot(attachee, ScrPoint.Bust) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
            if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Bust);
            using var nested = _nesting.Enter(ScrPoint.Bust, victim);
            if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "bust", useSlot.Script, ScrPoint.Bust);
            var run = ScrDispatcher.RunObject(new(ScrPoint.Bust, attachee, breaker, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            // ARC-SCRIPT-4275 (ledger BTP2): the teleport is only a request the script records (TT20), made by the next ping, after the break and the attack ended; the hero's is queued as the other hosts' are, an NPC's is recorded by Finish.
            var finished = Finish(run, HeroOnlyTeleportRefusal, writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
            return finished;
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-4206 (ledger DU4, OD15, IBS5): the BUST point of an item a critter holds that has just broken, the session's hook (<see cref="GameSessionOwner.AttachHeldItemBust"/>): <see cref="RunBust"/> with the breaker
    /// the session names (<see cref="SessionEventKinds.PlayerEntity"/>: the PC; another entity: that object of the shown map; null: none). A run is kept for the viewer (<see cref="TakeHeldItemBustRuns"/>); its answer is ignored.
    /// An item with no row the host reads (a kit or made item) runs nothing: no installed prototype carries the point (ledger IBS1).
    /// </summary>
    public AreaScriptedUse RunHeldItemBust(string item, string? breaker, ScrRuleProfile rules)
    {
        ArgumentNullException.ThrowIfNull(item); ArgumentNullException.ThrowIfNull(rules);
        var ran = RunBust(item, breaker is null ? null : BreakerRef(breaker), rules);
        if (ran.Run is not null)
        {
            while (_heldItemBustRuns.Count >= MaxPendingDestroyRuns) _heldItemBustRuns.Dequeue();
            _heldItemBustRuns.Enqueue(ran);
        }
        return ran;
    }

    /// <summary>ARC-SCRIPT-4206: every held-item BUST run since the last take, oldest first; the viewer shows their lines and awards.</summary>
    public IReadOnlyList<AreaScriptedUse> TakeHeldItemBustRuns()
    {
        if (_heldItemBustRuns.Count == 0) return [];
        var runs = _heldItemBustRuns.ToArray();
        _heldItemBustRuns.Clear();
        return runs;
    }

    private readonly Queue<AreaScriptedUse> _heldItemBustRuns = new();

    /// <summary>ARC-SCRIPT-2501: the rules of the latest run this host began, which a destroy point run nested in that run's effects takes (the original has one executor; the rule mode is the session's).</summary>
    private ScrRuleProfile Remember(ScrRuleProfile rules) => _lastRules = rules;

    private ScrRuleProfile? _lastRules;

    /// <summary>
    /// ARC-SCRIPT-2501 (ledger TD2, BS3, BD8): the destroy point (2) of <paramref name="victim"/>, an object of the shown map that an object destroy (0x43CCA0) is about to remove: the object is the triggerer and the attachee, no extra
    /// object, line 0 (0x441980 at 0x43CD0E), under <see cref="Admission"/>; its slot is kept as map changes (<see cref="SlotProperty"/>, keys scr2.*, no schema step). The caller reads <see cref="DyingStops"/> (return 0 keeps the object). An object that is not a
    /// row of the shown map, or has no script at the point, runs nothing.
    /// </summary>
    public AreaScriptedUse RunDestroyPoint(string victim, ScrRuleProfile rules)
    {
        using var _host = ScrRefusalRecord.ForHost("use-script RunDestroyPoint");
        ArgumentNullException.ThrowIfNull(victim); ArgumentNullException.ThrowIfNull(rules);
        var attachee = new ScrObjectRef(_shownMap, victim);
        if (Row(attachee) is not { } row || Slot(attachee, ScrPoint.Destroy) is not { Script: > 0 } useSlot) return new(AreaScriptedUseOutcome.NoTeleport, null, [], null, "no script at the point");
        if (_content is null) return Early(AreaScriptedUseOutcome.ContentUnavailable, "no script content", useSlot.Script, ScrPoint.Destroy);
        using var nested = _nesting.Enter(ScrPoint.Destroy, victim);
        if (nested.Verdict != ScrNestingVerdict.Run) return NestingBlocked(nested.Verdict, "destroy", useSlot.Script, ScrPoint.Destroy);
        var previous = _clicked;
        _clicked = (victim, row);
        try
        {
            var run = ScrDispatcher.RunObject(new(ScrPoint.Destroy, attachee, attachee, null), this, ObjectImmediateRun(rules, out var scope, attachee));
            return Finish(run, _ => "a teleport from a destroy script is not modelled", writeback => WriteObjectSlot(writeback, attachee), attachee, immediate: scope);
        }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-2501 (ledger TD2, BS3): a script's destroy of a scenery of the shown map. An object already destroyed (its map data's flag 0x1, or an earlier destroy) is left as it is; otherwise the scenery's destroy point (2) runs first, and
    /// a return of 0 (skip default, <see cref="DyingStops"/>) keeps it; else the session records it destroyed (the object condition, which the view reads as gone: not drawn, not picked, out of the vicinity lists). A script that destroys the
    /// scenery whose destroy point is running leaves it to that run (the original would run the point again, as flag 0x1 is set last). The runs the original ends at once (0x423FF0, 0x459740) are ended through <see cref="AreaScriptWorld.ObjectDestroyed"/> (ARC-SCRIPT-2514); the other clean-up is not modelled (BS3).
    /// </summary>
    private bool DestroyScenery(ScrObjectRef obj)   // ARC-SCRIPT-3565: a trap object too (the same object destroy 0x43CCA0)
    {
        if (AlreadyDestroyed(obj) || _nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        switch (RunDestroyPointGate(obj, false))
        {
            case DestroyPointFate.Failed: return false;
            case DestroyPointFate.Kept: return true;
        }
        return AlreadyDestroyed(obj) || DestroyStanding(obj);
    }

    // The destroy itself of a scenery, container, trap or (ARC-MAGIC-5821) door of the shown map, its destroy point asked already.
    private bool DestroyStanding(ScrObjectRef obj)
    {
        // ARC-WORLD-2502 (0x43CCA0 → 0x4639E0): a container's invulnerable items are dropped on its cell with the destroy (a junk pile only destroyed, a never generated 0x200 container regenerated first).
        var applied = ShownContainer(obj) && Place(obj) is { } cell
            ? NotedRemoval(_session.DestroyMapContainer(_session.Version, new SessionMapId(obj.Map), obj.Code, cell, IsJunkPile(obj), ItemScripts)).Disposition != GameSessionDisposition.Rejected
            : _session.ApplyChanges(_session.Version, null,
                [new(new SessionMapId(obj.Map), MapChangeKey.ForEntity(obj.Code, GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]).Disposition != GameSessionDisposition.Rejected;
        // ARC-SCRIPT-2514 (BS3c): the destroy (0x43CCA0) kills every goal run of the object (0x423FF0) and tells the spell runs (0x459740): the viewer's hosts end them.
        if (applied) _world?.ObjectDestroyed(obj);
        return applied;
    }

    private enum DestroyPointFate { Proceed, Kept, Failed }

    /// <summary>
    /// ARC-SCRIPT-2501 / ARC-SCRIPT-2644 (TD2): runs the destroy point (2) of <paramref name="obj"/> as the first step of its object destroy (0x43CCA0) and says what follows: <see cref="DestroyPointFate.Proceed"/> (no point, or it answered to go on, or the point's run
    /// destroyed the object itself), <see cref="DestroyPointFate.Kept"/> (the point answered 0), <see cref="DestroyPointFate.Failed"/> (the run did not apply: nothing is destroyed on a guess). The object's own destroy that the point raises again is left to the running one.
    /// </summary>
    private DestroyPointFate RunDestroyPointGate(ScrObjectRef obj, bool forBreak)
    {
        if (Slot(obj, ScrPoint.Destroy) is not { Script: > 0 }) return DestroyPointFate.Proceed;
        var ran = RunDestroyPoint(obj.Code, _lastRules ?? _session.Rules.Scripts);
        // ARC-SCRIPT-2686: only a break's or an item's gate keeps its run for the viewer (a script's destroy has its own caller to show it); ARC-SCRIPT-2749: every run is kept in order, so two deleting steps in one pass show both.
        if (forBreak) KeepDestroyPointRun(ran);
        // A point run that did not apply (a nested refusal the plan could not see, a callee the set does not admit) leaves the object and fails the run: the original has no such case, so nothing is destroyed on a guess.
        // ARC-SCRIPT-4378: a point run refused after a line applied at its line has done part of its work already, so the destroy neither goes on nor repeats it on a guess: the script's own answer stands (0 keeps the object, 1 lets it go).
        if (!AnswerStands(ran)) return DestroyPointFate.Failed;
        if (DyingStops(ran)) return DestroyPointFate.Kept;
        return DestroyPointFate.Proceed;
    }

    /// <summary>
    /// ARC-SCRIPT-2644 (ledger TD2, OD7–OD11): the session's gate for the break's object destroy (<see cref="GameSessionOwner.AttachObjectDestroyGate"/>): a door, container (after its drop), trap or busted scenery of the shown map that the break is about to destroy runs its destroy point (2) first
    /// (0x43F1C0 → 0x43CCA0, the object as the triggerer and the attachee), and the answer 0 (or a run that did not apply) keeps it. False: the object stays. An object of another map, one with no destroy point, or one whose point is already running (it destroyed itself) answers true.
    /// </summary>
    public bool BreakMayDestroy(SessionObjectTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Map.RuntimeMap != _shownMap) return true;
        var obj = new ScrObjectRef(_shownMap, target.Entity);
        // The row's own entity id is the code the scripts and the guard use (the viewer names a container by its inventory holder id).
        if (_content is null || Row(obj) is not { } row) return true;
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (_nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        return RunDestroyPointGate(obj, true) == DestroyPointFate.Proceed;
    }

    /// <summary>
    /// ARC-SCRIPT-2722 (ledger TD2, OD12): the session's gate for the break's item deletion (<see cref="GameSessionOwner.AttachItemDestroyGate"/>): an item that is hit again after its first break is deleted through the object destroy
    /// (the break's items case, ledger BS3g), which runs the item's destroy point (2) first (the item as the triggerer and the attachee). The answer 0, or a run that did not apply, keeps the item. False: the item stays. An item carried here from another map reads the row of its origin map (ARC-SCRIPT-2749); an item that has no row the host reads (held by a critter with no origin map, a made or kit item: open), one with no destroy point, or one whose point is already running (it destroyed itself) answers true. The run is kept for the viewer
    /// (<see cref="TakeDestroyPointRuns"/>).
    /// </summary>
    public bool ItemMayDestroy(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var obj = new ScrObjectRef(_shownMap, entity);
        if (_content is null) return true;
        // ARC-SCRIPT-2749: an item carried here from another map has no row of the shown map: its row is read by identity from its origin map (as an item's use script reads it), and stands as the row of the run for the gate's length.
        var carried = Row(obj) is null ? CarriedItemRow(obj) : null;
        var row = carried ?? Row(obj);
        if (row is not { Type: >= FirstItemType and <= LastItemType }) return true;
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (_nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        var previous = _clicked;
        if (carried is not null) _clicked = (obj.Code, carried);
        try { return RunDestroyPointGate(obj, true) == DestroyPointFate.Proceed; }
        finally { _clicked = previous; }
    }

    /// <summary>
    /// ARC-SCRIPT-4203 (ledger BD8): the engine's own destroy of an NPC of the shown map (a decayed body, 0x45EB50 → 0x43CCA0): its destroy point (2) runs first, the NPC as the triggerer and the attachee, line 0.
    /// False: the NPC stays (the point answered 0, or its run did not apply). True for an NPC with no destroy point, an object that is no NPC of the shown map, or a host without script content. The run is kept for
    /// the viewer (<see cref="TakeDestroyPointRuns"/>).
    /// </summary>
    public bool DestroyPointAllows(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var obj = new ScrObjectRef(_shownMap, entity);
        if (_content is null || Row(obj) is not { Type: NpcType } row) return true;
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (_nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return true;
        return RunDestroyPointGate(obj, true) == DestroyPointFate.Proceed;
    }

    /// <summary>
    /// ARC-MAGIC-5821 (ledger DZ2–DZ5): goal 32 (0x424D00 → 0x43CCA0) on an object of the shown map, the end of an eye candy that destroys its object (Disintegrate): an NPC, a companion held here from any map, a created critter, a door, a scenery,
    /// a container, a trap or an item on the ground. Its destroy point (2) runs first (the run is kept for <see cref="TakeDestroyPointRuns"/>); the answer 0 keeps the object, which stays off, as goal 32 set it before the call. Otherwise the object
    /// is destroyed as a script's destroy does it: the invulnerable items on its tile, everything else it holds gone with it, its party links, goal runs and spell runs ended. The hero is not destroyed (its death stands).
    /// Limit: a companion carried here from another map has no row its destroy point could run on (no installed companion has one).
    /// A junk pile the session made answers <see cref="AreaGoalDestroyOutcome.NoObject"/>: it is invulnerable, so no spell that destroys takes it (ledger R5837-1, R5837-4).
    /// </summary>
    public AreaGoalDestroy DestroyByGoal(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var obj = new ScrObjectRef(_shownMap, entity);
        if (_session.IsItemDestroyed(obj.Code)) return new(AreaGoalDestroyOutcome.Gone);
        if (!IsPc(obj) && _session.QueryItemLies(new SessionMapId(_shownMap), obj.Code)) return DestroyLyingByGoal(obj);
        if (IsPc(obj) || Row(obj) is not { } row) return new(AreaGoalDestroyOutcome.NoObject);
        obj = new ScrObjectRef(_shownMap, EntityId(row));
        if (AlreadyDestroyed(obj) || _session.IsItemDestroyed(obj.Code) || _nesting.IsRunning(ScrPoint.Destroy, obj.Code)) return new(AreaGoalDestroyOutcome.Gone);
        // MG49: nothing in the original asks whether the creature died; Steamwoven leaves a living one alone.
        if (row.Type == NpcType && !_session.Rules.Magic.EyeCandyDestroysTheLiving && !_session.QueryNpcDeadByLife(obj.Code)) return new(AreaGoalDestroyOutcome.Alive);
        var away = CarriedFromAway(obj);
        if (!away)
        {
            var fate = RunDestroyPointGate(obj, true);
            if (fate == DestroyPointFate.Failed) return new(AreaGoalDestroyOutcome.Refused);
            if (fate == DestroyPointFate.Kept)
            {
                SwitchOffByGoal(obj, row);
                return new(AreaGoalDestroyOutcome.Kept);
            }
            if (AlreadyDestroyed(obj) || _session.IsItemDestroyed(obj.Code)) return new(AreaGoalDestroyOutcome.Destroyed);
        }
        var mark = _removalMessages.Count;
        var destroyed = row.Type is PortalObjectType or ContainerObjectType or Arcanum.Data.Combat.CombatFieldReader.SceneryType or Arcanum.Data.Combat.CombatFieldReader.TrapType ? DestroyStanding(obj)
            : row.Type == NpcType && (CreatedCritter(obj) ? RemoveCreatedCritter(obj, Place(obj)) : DestroyNpcByGoal(obj, away));
        var lines = _removalMessages.GetRange(mark, _removalMessages.Count - mark);
        _removalMessages.RemoveRange(mark, lines.Count);
        return new(destroyed ? AreaGoalDestroyOutcome.Destroyed : AreaGoalDestroyOutcome.Refused) { Messages = lines };
    }

    // An item on the ground, whatever laid it there. One made at run time or of the hero's kit has no row (and no destroy point); one brought from another map reads its origin's row, which stands as the row of the run (as in ItemMayDestroy).
    private AreaGoalDestroy DestroyLyingByGoal(ScrObjectRef item)
    {
        if (_nesting.IsRunning(ScrPoint.Destroy, item.Code)) return new(AreaGoalDestroyOutcome.Gone);
        var carried = Row(item) is null ? CarriedItemRow(item) : null;
        if ((carried ?? Row(item)) is { } row)
        {
            var previous = _clicked;
            if (carried is not null) _clicked = (item.Code, carried);
            DestroyPointFate fate;
            try { fate = RunDestroyPointGate(item, true); }
            finally { _clicked = previous; }
            if (fate == DestroyPointFate.Failed) return new(AreaGoalDestroyOutcome.Refused);
            if (fate == DestroyPointFate.Kept)
            {
                SwitchOffByGoal(item, row);
                return new(AreaGoalDestroyOutcome.Kept);
            }
            if (_session.IsItemDestroyed(item.Code)) return new(AreaGoalDestroyOutcome.Destroyed);
        }
        return new(DestroyLying(item) ? AreaGoalDestroyOutcome.Destroyed : AreaGoalDestroyOutcome.Refused);
    }

    private bool DestroyLying(ScrObjectRef item)
    {
        if (_session.DestroyLyingItem(_session.Version, item.Code).Disposition == GameSessionDisposition.Rejected) return false;
        _world?.ObjectDestroyed(item);
        return true;
    }

    // The NPC leaves its leader, of whichever kind, and frees its own followers (0x45E180), before its invulnerable items drop where it stands.
    private bool DestroyNpcByGoal(ScrObjectRef npc, bool away)
    {
        if (Place(npc) is not { } cell) return false;
        if (NotedRemoval(_session.DestroyMapNpc(_session.Version, new SessionMapId(StateMap(npc)), npc.Code, cell, leaveLeaders: true, scripts: ItemScripts, dropMap: DropMapOfCarried(npc))).Disposition == GameSessionDisposition.Rejected) return false;
        NpcDestroyed(away ? new(_shownMap, npc.Code) : npc);
        return true;
    }

    // 0x43D0E0: goal 32 writes "off" before it asks the destroy. A respawning scenery its break switched off already is left to its respawn.
    private void SwitchOffByGoal(ScrObjectRef obj, AreaObjectRecord row)
    {
        var map = new SessionMapId(StateMap(obj));
        if (row.Type == Arcanum.Data.Combat.CombatFieldReader.SceneryType
            && _session.QueryObjectCondition(map, obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Off) return;
        _session.ApplyChanges(_session.Version, null, [new(map, MapChangeKey.ForEntity(obj.Code, OffProperty), 1)]);
    }

    /// <summary>
    /// ARC-SCRIPT-2749 (ledger BS3g): every destroy-point run the gates made since the last take, oldest first (two deleting steps of one pass, such as an armour and a weapon wearing out under one attack, each keep their own run); the viewer shows their lines and awards.
    /// </summary>
    public IReadOnlyList<AreaScriptedUse> TakeDestroyPointRuns()
    {
        if (_destroyPointRuns.Count == 0) return [];
        var runs = _destroyPointRuns.ToArray();
        _destroyPointRuns.Clear();
        return runs;
    }

    private readonly Queue<AreaScriptedUse> _destroyPointRuns = new();

    // A host nobody drains (a test, a map with no viewer) keeps a bounded tail: the oldest run goes first.
    private const int MaxPendingDestroyRuns = 64;

    private void KeepDestroyPointRun(AreaScriptedUse ran)
    {
        while (_destroyPointRuns.Count >= MaxPendingDestroyRuns) _destroyPointRuns.Dequeue();
        _destroyPointRuns.Enqueue(ran);
    }

    // ARC-SCRIPT-2501: a scenery of the shown map.
    private bool ShownScenery(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.SceneryType };

    // ARC-SCRIPT-3565: a trap object (type 17) of the shown map.
    private bool ShownTrapObject(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.TrapType };

    // ARC-WORLD-2502: a container of the shown map (including a junk pile, prototype 3043).
    private bool ShownContainer(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.ContainerType };

    // ARC-WORLD-2502 (DD2): a junk pile, which the destroy's inventory step (0x4639E0) leaves alone.
    private bool IsJunkPile(ScrObjectRef obj) => Row(obj) is { PrototypeNumber: SessionObjectFacts.JunkPilePrototypeFile };

    // ARC-SCRIPT-2501: why the destroy point of a scenery cannot run (null: it has none, or its script is readable; ARC-SCRIPT-3527: a command
    // outside the destroy-point set fails its own line of the run).
    private string? DestroyPointRefusal(ScrObjectRef obj)
    {
        if (Slot(obj, ScrPoint.Destroy) is not { Script: > 0 } own) return null;
        return Script(own.Script) is { Status: ScrScriptStatus.Found, Program: not null } ? null : $"destroy of {obj.Code} runs its destroy script {own.Script}, which is unreadable";
    }

    /// <summary>ARC-SCRIPT-4119: whether a script destroyed <paramref name="entity"/> of the shown map, a companion carried here read on the map that keeps its record.</summary>
    public bool DestroyedHere(string entity) => Destroyed(_session, StateMap(new(_shownMap, entity)), entity);
}
