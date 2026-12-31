// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>What a script's change of one object comes to: the reason it cannot be made, or the one step that makes it.</summary>
internal readonly record struct ObjectChangePlan
{
    private ObjectChangePlan(string? refusal, ObjectChangeStep step) => (Refusal, Step) = (refusal, step);

    /// <summary>Why the change cannot be made; null when <see cref="Step"/> makes it.</summary>
    public string? Refusal { get; }

    /// <summary>The step that makes the change; <see cref="ObjectChangeStep.None"/> when it is refused.</summary>
    public ObjectChangeStep Step { get; }

    public static ObjectChangePlan Refuse(string why) => new(why, ObjectChangeStep.None);

    public static implicit operator ObjectChangePlan(ObjectChangeStep step) => new(null, step);
}

/// <summary>The steps a plan of <see cref="AreaUseScriptHost"/> can name. A destroy step looks first whether the object is gone already.</summary>
internal enum ObjectChangeStep
{
    None,
    DestroyThrownItem,
    DestroyItemInUse,
    DestroyItemOnGround,
    DestroyScenery,
    DestroyCreatedCritter,
    DestroyNpc,
    KillHero,
    KillNpc,
    ToggleNpcStoredOff,
    ToggleScenery,
    ToggleNpc,
}

/// <summary>The steps of the changes one run was allowed, from its check to its apply. Made only when the run changes an object in a planned way. Equal requests of one run are checked against the same state, so they share a step.</summary>
internal sealed class ObjectChangePlans
{
    private readonly Dictionary<ScrObjectStateRequest, ObjectChangeStep> _steps = [];

    public void Add(ScrObjectStateRequest request, ObjectChangePlan plan) => _steps[request] = plan.Step;

    public ObjectChangeStep StepOf(ScrObjectStateRequest request) => _steps.GetValueOrDefault(request);
}

/// <summary>Destroy, kill and toggle state (off and on): one method per kind decides, before anything applies, whether the change can be made and by which step; <see cref="MakeObjectChange"/> only carries that step out.</summary>
public sealed partial class AreaUseScriptHost
{
    // A transform is made by the run's own transform (FinishTransforming) or by the thrown-item host, never as a plain change: one that no host planned is refused.
    private ObjectChangePlan PlanObjectChange(ScrObjectStateRequest request) => request.Change switch
    {
        ScrObjectStateChange.Destroy => PlanDestroy(request.Object),
        ScrObjectStateChange.Kill => PlanKill(request.Object),
        ScrObjectStateChange.Transform => ObjectChangePlan.Refuse($"transform of {request.Object.Code} into prototype {request.Value} was planned by no host"),
        _ => PlanToggle(request),
    };

    // False when the session refuses the step, or when no plan of the run allowed the request.
    private bool MakeObjectChange(ScrObjectStateRequest request, ObjectChangePlans? plans)
    {
        var obj = request.Object;
        return (plans?.StepOf(request) ?? ObjectChangeStep.None) switch
        {
            ObjectChangeStep.DestroyThrownItem => _session.IsItemDestroyed(obj.Code) || DestroyLying(obj),
            ObjectChangeStep.DestroyItemInUse => DestroyItemInUse(obj),
            ObjectChangeStep.DestroyItemOnGround => DestroyItemOnGround(obj),
            ObjectChangeStep.DestroyScenery => DestroyScenery(obj),
            ObjectChangeStep.DestroyCreatedCritter => AlreadyDestroyed(obj) || RemoveCreatedCritter(obj, Place(obj)),
            ObjectChangeStep.DestroyNpc => AlreadyDestroyed(obj) || DestroyNpc(obj),
            ObjectChangeStep.KillHero => ScrEffectApplier.KillHero(_session, _world?.HeroKilled),
            ObjectChangeStep.KillNpc => _world!.Kill!(Here(obj)),
            ObjectChangeStep.ToggleNpcStoredOff => ToggleNpcStoredOff(obj),
            ObjectChangeStep.ToggleScenery => ToggleScenery(obj),
            ObjectChangeStep.ToggleNpc => ToggleNpc(obj),
            _ => false,
        };
    }

    private ObjectChangePlan PlanDestroy(ScrObjectRef obj)
    {
        ObjectChangePlan Refused(object why) => ObjectChangePlan.Refuse($"destroy of {obj.Code} is refused by the session ({why})");
        // The thrown item destroys itself (ledger TZ4). The destroy script of an item on the ground is not run, so an item that carries one refuses the run; a full durability budget refuses it here,
        // before an earlier effect of the run applies (ARC-SCRIPT-3646, ARC-SCRIPT-4077).
        if (_thrown is { } flying && flying.Item == obj)
            return flying.HasDestroyScript ? ObjectChangePlan.Refuse($"destroy of {obj.Code}, the thrown item, runs its destroy script, which is not modelled")
                : _session.LyingItemDestructionRefusal(obj.Code) is { } full ? ObjectChangePlan.Refuse($"destroy of {obj.Code}, the thrown item, is refused by the session ({full})")
                : ObjectChangeStep.DestroyThrownItem;
        // The item whose use script runs destroys itself and leaves its user's list (ledger VT6; the food use script 30282 ends by it, ARC-SCRIPT-1481).
        if (_itemUse is { } used && used.Equals(obj))
            return !_session.IsItemDestroyed(used.Code)
                && (_itemUser is { } eater ? _session.NpcItemRemovalRefusal(eater.Code, used.Code, ItemScripts) : _session.UsedItemDestructionRefusal(used.Code, ItemScripts)) is { } why
                ? ObjectChangePlan.Refuse($"destroy of the item in use {used.Code} is refused by the session ({why})") : ObjectChangeStep.DestroyItemInUse;
        // An item lying on the shown map (ledger KV6, ARC-SCRIPT-2323).
        if (LyingScriptItem(obj))
            return Slot(obj, ScrPoint.Destroy) is { Script: > 0 } ? ObjectChangePlan.Refuse($"destroy of {obj.Code}, an item on the ground, runs its destroy script, which is not modelled")
                : _session.LyingItemDestructionRefusal(obj.Code) is { } full ? ObjectChangePlan.Refuse($"destroy of {obj.Code}, an item on the ground, is refused by the session ({full})")
                : ObjectChangeStep.DestroyItemOnGround;
        // A scenery, trap object or container of the shown map: its destroy script runs first, and the session's budgets may refuse to lay down a container's invulnerable items (ledger BS3, ARC-SCRIPT-2501, ARC-WORLD-2502).
        if (ShownScenery(obj) || ShownContainer(obj) || ShownTrapObject(obj))
        {
            if (AlreadyDestroyed(obj)) return ObjectChangeStep.DestroyScenery;
            if (DestroyPointRefusal(obj) is { } unreadable) return ObjectChangePlan.Refuse(unreadable);
            return ShownContainer(obj) && Place(obj) is { } containerCell
                && _session.DestroyMapContainerRefusal(new SessionMapId(obj.Map), obj.Code, containerCell, IsJunkPile(obj), ItemScripts) is { } containerWhy ? Refused(containerWhy) : ObjectChangeStep.DestroyScenery;
        }
        var carriedHere = CarriedFromAway(obj);
        if (obj.Map != _shownMap && !carriedHere || IsPc(obj) || Row(obj) is not { Type: NpcType } npc)
            return ObjectChangePlan.Refuse($"destroy of {obj.Code} is not modelled (only an NPC, a scenery, a container, a trap object or a lying item of the shown map)");
        // One destroyed in its map data, or by an earlier run, is left as it is (ledger TD2).
        if (AlreadyDestroyed(obj)) return ObjectChangeStep.DestroyNpc;
        if (CreatedCritter(obj))
        {
            if (carriedHere) return ObjectChangePlan.Refuse($"destroy of {obj.Code}, a created critter carried from another map, is not modelled");
            // The session's removal of a created critter drops its items and unlinks it itself, so only its destroy script is asked (ARC-SCRIPT-3941).
            if (Place(obj) is { } createdCell && _session.DestroyCreatedObjectRefusal(obj.Code, createdCell, ItemScripts) is { } createdWhy) return Refused(createdWhy);
            return LoadedSlot(npc, ScrPoint.Destroy) is { Script: not 0 } ownDestroy ? ObjectChangePlan.Refuse($"destroy of {obj.Code} runs its destroy script {ownDestroy.Script}, which is not modelled")
                : ObjectChangeStep.DestroyCreatedCritter;
        }
        // The destroy drops the NPC's invulnerable items (0x4639E0), which the session's budgets may refuse; a follower leaves the party with it (0x45E180), and with no tile its items could not be laid down (ARC-WORLD-2493, ARC-SCRIPT-4119).
        if (Place(obj) is { } dropCell)
        {
            if (_session.DestroyMapNpcRefusal(new SessionMapId(StateMap(obj)), obj.Code, dropCell, ItemScripts, DropMapOfCarried(obj)) is { } dropWhy) return Refused(dropWhy);
        }
        else if (carriedHere || _session.QueryCompanion(obj.Code).Standing != CompanionStanding.Free)
            return ObjectChangePlan.Refuse($"destroy of {obj.Code}, a companion with no tile, is not modelled");
        // The map change does not reach the session's destroy, which unlinks (0x45E180), so a leader or follower of an NPC is left as it is (ARC-SCRIPT-1842).
        if (_session.QueryLeader(obj.Code) is { } leader && leader != SessionEventKinds.PlayerEntity || _session.QueryFollowerTreeWithDead(obj.Code).Count > 0)
            return ObjectChangePlan.Refuse($"destroy of {obj.Code}, which leads or follows an NPC, is not modelled");
        // The destroy script of an NPC placed on the shown map runs first; one carried from another map has no row here to run it on (ledger TD2, CC1, ARC-SCRIPT-2963).
        if (carriedHere && LoadedSlot(npc, ScrPoint.Destroy) is { Script: not 0 } own) return ObjectChangePlan.Refuse($"destroy of {obj.Code} runs its destroy script {own.Script}, which is not modelled");
        return !carriedHere && DestroyPointRefusal(obj) is { } npcPointWhy ? ObjectChangePlan.Refuse(npcPointWhy) : ObjectChangeStep.DestroyNpc;
    }

    // The item being used goes out of its user's list (0x43CCA0): the hero's through the session's used-item destruction, an NPC's food as its spent food does (ARC-SCRIPT-1481, ARC-SCRIPT-1590).
    private bool DestroyItemInUse(ScrObjectRef used)
    {
        if (_session.IsItemDestroyed(used.Code)) return true;
        // The original only marks the object destroyed and reads its complexity afterwards (0x461540): the food script reads its power ratio (action 91) after its own destroy, so the complexity is kept for the rest of the run (ledger VT8, ARC-DEV-1591).
        _destroyedUseComplexity = (used, ComplexityOf(used));
        var removed = _itemUser is { } eater ? _session.RemoveItemFromNpc(_session.Version, eater.Code, used.Code, ItemScripts) : _session.DestroyUsedItemWithLines(_session.Version, used.Code, ItemScripts);
        if (removed.Disposition == GameSessionDisposition.Rejected) return false;
        _removalMessages.AddRange(removed.Messages);
        return true;
    }

    private bool DestroyItemOnGround(ScrObjectRef item)
    {
        // Known defect, kept until #6115 repairs it (delete this line): an item that an earlier step of the same run took off the ground is taken for an NPC, which leaves a stray destroyed mark under its number.
        if (!LyingScriptItem(item)) return AlreadyDestroyed(item) || DestroyNpc(item);
        return _session.IsItemDestroyed(item.Code) || DestroyLying(item);
    }

    // The NPC's invulnerable items are dropped on its cell with the destroy (0x43CCA0 → 0x4639E0); one with no cell is destroyed with its list. A companion carried from another map is destroyed on the map that keeps its record,
    // its items dropped where it stands (ARC-WORLD-2493, ARC-SCRIPT-4119).
    private bool DestroyNpc(ScrObjectRef npc)
    {
        var kept = new SessionMapId(StateMap(npc));
        var away = CarriedFromAway(npc);
        // The destroy script runs before the leave and the drop (0x43CD0E), a companion's too: an answer 0 keeps the NPC, a run that did not apply destroys nothing on a guess (ledger TD2, CC1, ARC-SCRIPT-2963).
        if (!away && !_nesting.IsRunning(ScrPoint.Destroy, npc.Code))
        {
            switch (RunDestroyPointGate(npc, false))
            {
                case DestroyPointFate.Failed: return false;
                case DestroyPointFate.Kept: return true;
            }
            if (AlreadyDestroyed(npc)) return true;
        }
        var destroyed = Place(npc) is { } cell
            ? NotedRemoval(_session.DestroyMapNpc(_session.Version, kept, npc.Code, cell, scripts: ItemScripts, dropMap: DropMapOfCarried(npc)))
            : _session.ApplyChanges(_session.Version, null, [new(kept, MapChangeKey.ForEntity(npc.Code, DestroyedProperty), 1)]);
        if (destroyed.Disposition == GameSessionDisposition.Rejected) return false;
        NpcDestroyed(away ? new(_shownMap, npc.Code) : npc);
        return true;
    }

    // The hero's death goes through the session's life step, which needs no combat values and no AI host (the altar tile script 2151, ARC-SCRIPT-3929).
    private ObjectChangePlan PlanKill(ScrObjectRef obj) =>
        IsPc(obj) ? _session.QueryHero() is null ? ObjectChangePlan.Refuse("kill of pc needs a hero") : ObjectChangeStep.KillHero
        : !StandsHere(obj) ? ObjectChangePlan.Refuse($"kill of {obj.Code} is not modelled (only an NPC of the shown map)")
        : _world?.Kill is null || !_world.CanKill(Here(obj)) ? ObjectChangePlan.Refuse($"kill of {obj.Code} needs its combat values")
        : ObjectChangeStep.KillNpc;

    // Toggle state flips the object flag "off". A destroyed or respawning-off scenery is out of the vicinity lists, so only one named directly comes here (ledger OT8, ARC-SCRIPT-2324).
    private ObjectChangePlan PlanToggle(ScrObjectStateRequest request) =>
        request.Change == ScrObjectStateChange.ToggleOff && ShownScenery(request.Object) ? ObjectChangeStep.ToggleScenery
        : !StandsHere(request.Object) ? ObjectChangePlan.Refuse($"toggle state of {request.Object.Code} is not modelled (only an NPC of the shown map)")
        : ((Number(Row(request.Object)!, ObjectFlagsSlot) ?? 0) & OffObjectFlag) != 0 ? ObjectChangeStep.ToggleNpcStoredOff
        : ObjectChangeStep.ToggleNpc;

    // An NPC its map data stores off is switched on, and off again, through the session's object-flag change over the data's (ARC-SCRIPT-1360). A created critter an earlier step of the run removed has no row any more.
    private bool ToggleNpcStoredOff(ScrObjectRef npc)
    {
        if (Row(npc) is not { } row) return ToggleNpc(npc);
        var data = Number(row, ObjectFlagsSlot) ?? 0;
        return _session.WriteObjectFlag(_session.Version, npc.Code, SessionObjectFlagField.Object, OffObjectFlag, !NpcOff(_session, StateMap(npc), npc.Code, data), dataHas: true).Disposition != GameSessionDisposition.Rejected;
    }

    // The record keeps 1 for off and 0 for on over a data that stores it off, and is cleared when the flag is back to what the data stores, so an even number of toggles leaves no record.
    private bool ToggleScenery(ScrObjectRef scenery)
    {
        var map = new SessionMapId(scenery.Map);
        var dataOff = ((Number(Row(scenery)!, ObjectFlagsSlot) ?? 0) & OffObjectFlag) != 0;
        var willBeOff = !_session.QueryObjectOff(map, scenery.Code, dataOff);
        return _session.ApplyChanges(_session.Version, null, [new(map, SessionItemOff.Key(scenery.Code), willBeOff == dataOff ? null : willBeOff ? 1 : 0)]).Disposition != GameSessionDisposition.Rejected;
    }

    // An NPC its map data stores on keeps the toggle's own key.
    private bool ToggleNpc(ScrObjectRef npc) =>
        _session.ApplyChanges(_session.Version, null, [new(new SessionMapId(StateMap(npc)), MapChangeKey.ForEntity(npc.Code, OffProperty), SwitchedOff(_session, npc.Map, npc.Code) ? null : 1)])
            .Disposition != GameSessionDisposition.Rejected;
}
