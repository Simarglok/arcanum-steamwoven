// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    // ARC-SCRIPT-3915 (slice 3d of epic #3523, ledger TZ50-TZ53): a run of this host with a transform (40) of its attachee. The transform is planned before anything applies (TransformRefusal; a second one or a dialog action beside it is refused too), so
    // a run that cannot make it is left unapplied whole with the reason. The requests that name the made critter cannot be checked before it exists: its object states are planned and applied in action order after the transform, one the host cannot
    // apply is left out and noted; the other families that name it (calls, lines, float lines, eye candies, ...) are checked and applied together after the run's own, as a thrown item's are (TZ10). The attachee's own write-back goes to the destroyed old object
    // in the original (TZ1), so none is stored.
    private AreaScriptedUse FinishTransforming(ScrRunResult run, Func<ScrTeleport, string?>? teleportRefusal, Func<ScrWriteback, bool> write, ScrObjectRef? attachee, bool takesSlides, bool takesDialog)
    {
        var asked = run.Effects.ObjectStates.Where(request => request.Change == ScrObjectStateChange.Transform).ToArray();
        RefusedRequest = asked[asked.Length > 1 ? 1 : 0];
        var refusal = asked.Length > 1 ? "a second transform in one run is not modelled"
            : run.Effects.Dialog is not null ? "a dialog action together with a transform is not modelled" : TransformRefusal(asked[0]);
        if (refusal is not null) return new(AreaScriptedUseOutcome.EffectsRejected, null, [], run, $"script {run.Script}: {refusal}");
        RefusedRequest = null;
        var transforming = new TransformingRun(ScrTransformedObject.Placeholder(asked[0].Object.Map, 1));
        var (others, named) = run.Effects.SplitByName(transforming.Placeholder);
        _transforming = transforming;
        var own = FinishRun(run.WithEffects(others), teleportRefusal, write, attachee, takesSlides, takesDialog);
        _transforming = null;
        if (transforming.Made is not { } made) return own;
        if (!named.IsEmpty && own.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)
        {
            var tail = FinishRun(run.WithEffects(named.Rebind(transforming.Placeholder, made)), teleportRefusal, _ => true, made, takesSlides, takesDialog);
            if (tail.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)
                own = own with { Lines = [.. own.Lines, .. tail.Lines], Printed = [.. own.Printed, .. tail.Printed], NpcTeleports = [.. own.NpcTeleports, .. tail.NpcTeleports] };
            else
            {
                // ARC-SCRIPT-4217: a failed apply of the tail keeps its reason in the left-out note.
                transforming.LeftOut.Add(_applyRefused is { } tailWhy ? $"{tail.Detail}: {tailWhy}" : tail.Detail);
                _applyRefused = null;
            }
        }
        // A run already rejected is recorded once, by Finish.
        if (transforming.LeftOut.Count == 0 || own.Outcome is not (AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)) return own;
        var left = $"left out on the made critter: {string.Join("; ", transforming.LeftOut)}";
        ScrRefusalRecord.Shared.RejectEffects(run.Script ?? 0, run.Point, ScrRefusalRecord.CurrentHost, left);
        return own with { Detail = $"{own.Detail}; {left}" };
    }

    private sealed class TransformingRun(ScrObjectRef placeholder)
    {
        public ScrObjectRef Placeholder { get; } = placeholder;
        public ScrObjectRef? Made { get; set; }
        public List<string> LeftOut { get; } = [];
        /// <summary>Whether the run's plan before anything applies leaves the request to the transform's own plan and steps.</summary>
        public bool Owns(ScrObjectStateRequest request) => request.Change == ScrObjectStateChange.Transform || request.Object == Placeholder || request.Other == Placeholder;
    }

    private TransformingRun? _transforming;
    // The objects whose destroy script runs inside their own transform now (ApplyTransform).
    private readonly HashSet<ScrObjectRef> _inTransform = [];

    // A run that changes no object ends here, before the closures below are made.
    private bool ApplyStatesOfRun(ScrEffects effects, ObjectChangePlans? plans) => effects.ObjectStates.Count == 0 || ApplyPlannedStates(effects, plans);

    private bool ApplyPlannedStates(ScrEffects effects, ObjectChangePlans? plans) => _transforming is not { } transforming
        ? ScrEffectApplier.ApplyObjectStates(effects, request =>
        {
            if (ApplyObjectState(request, plans)) return true;
            RefusedRequest = request;
            return false;
        })
        : ScrEffectApplier.ApplyTransformingStates(effects.ObjectStates, request => ApplyObjectState(request, plans),
            request =>
            {
                if ((transforming.Made = ApplyTransform(request, keepRemovalLines: true)) is { } made && !TransformsItemInUse(request.Object)) _world!.TransformMade(made.Code);
                return transforming.Made;
            },
            request =>
            {
                var (ok, why) = ApplyMadeRequest(request);
                if (why is not null) transforming.LeftOut.Add(why);
                return ok;
            });

    /// <summary>ARC-SCRIPT-2198: the first reason the dialog host cannot apply the state requests of a talk run through this host, or null. A talk run holds disband (22) and create item (66) of the shown map's objects (the same plan as a use run's:
    /// the party, the item prototype and the holder's list), and the slots of other objects its change script (99) and call-ex callees wrote (<see cref="CanWriteObjectSlot"/>). ARC-SCRIPT-2440: and one transform of a placed NPC (40,
    /// <see cref="TransformRefusal"/>); any other transform is refused whole. <paramref name="plans"/> goes back to <see cref="ApplyObjectState"/> with the run's requests.</summary>
    internal string? TalkStateRefusal(ScrEffects effects, out ObjectChangePlans? plans)
    {
        plans = null;
        RefusedRequest = null;
        var transforms = effects.ObjectStates.Where(request => request.Change == ScrObjectStateChange.Transform).ToArray();
        if (transforms.Length > 1) { RefusedRequest = transforms[1]; return "a second transform in one run is not modelled"; }
        foreach (var request in transforms)
            if (TransformRefusal(request) is { } refusal) { RefusedRequest = request; return refusal; }
        // ARC-SCRIPT-3565: the trap object destroy of a talk run is planned as a use run's is.
        if (TrapDestroyRefusal(effects) is { } refusedTrap) return refusedTrap;
        // ARC-SCRIPT-3565: use item with skill of a talk run is planned as a use run's is.
        if (SkillUseRefusal(effects.SkillUses) is { } refusedSkill) return refusedSkill;
        // ARC-SCRIPT-3526: add effect and remove effect of a talk run are planned as a use run's are.
        if (EffectChangeRefusal(effects.EffectChanges) is { } refusedEffect) return refusedEffect;
        foreach (var write in effects.SlotWrites)
            if (!CanWriteObjectSlot(write)) { RefusedRequest = write; return $"the slot of point {write.Point} of {write.Attachee?.Code} cannot be stored (no loaded element on the shown map)"; }
        // ARC-SCRIPT-3562: create object and the sector toggle of a talk run are planned as a use run's are.
        if (Creatable(effects) is { } refusedCreation) return $"create object {refusedCreation}";
        // ARC-SCRIPT-3563: every other request of the run is planned by the use run's own plan (the damage, heal, attack and cast kinds and give spell mastery the dialog host plans itself).
        var planned = effects.ObjectStates.Where(request => request.Change != ScrObjectStateChange.Transform && !TalkHostPlans(request.Change)).ToArray();
        return planned.Length == 0 && effects.WorldChanges.Count == 0 ? null : ObjectStateRefusal(effects.WorldChanges, planned, out plans);
    }

    /// <summary>
    /// ARC-SCRIPT-2440, ARC-SCRIPT-2506 (ledger TI5, TI5b, exe read 2026-11-17, F1–F12): why a transform (40) of <paramref name="request"/>'s object into critter prototype <see cref="ScrObjectStateRequest.Value"/> cannot be applied here, or null.
    /// Modelled: an NPC of the shown map, placed or (ARC-SCRIPT-3941) created, not already destroyed, becomes a created critter of the prototype's file (the script's number + 20, F1) on its tile in the session, or the item of an item prototype lying there (<see cref="ItemOfCreature"/>); it starts from its prototype alone (F2; its inventory
    /// is the host's restock of a created critter, F4) and carries the old NPC's hit-point and fatigue percentages (F2, F3: <see cref="TransformDamage"/>, through <see cref="AreaScriptWorld.CarryVitals"/> when either is below 100); the old NPC's destroy
    /// script (point 2) runs first and a refusal of it keeps the old NPC while the made critter stands (F6); then the old NPC is destroyed as a script destroy does (the map change, its invulnerable items dropped on its tile, F4), a follower of the PC
    /// leaves the party and an NPC's leader and followers are unlinked (F5). The old art's rotation goes to the made critter as its recorded place (ARC-SCRIPT-2519, <see cref="AreaScriptWorld.NpcFacing"/>). The AI focus, enemy list, combat entries and items left in the destroyed holder need no code (ledger TI5c: the original leaves the handle in place and its readers refuse a destroyed object, as ours do).
    /// </summary>
    internal string? TransformRefusal(ScrObjectStateRequest request)
    {
        var obj = request.Object;
        string Not(string why) => $"transform of {obj.Code} into prototype {request.Value} is not modelled ({why})";
        if (ScrTransformedObject.Is(obj)) return Not("the object a transform made");
        // ARC-SCRIPT-3915: the old object's destroy script runs inside its transform; a transform of it there would create critters and run that script again without end.
        if (_inTransform.Contains(obj)) return Not("it is being transformed already: its destroy script transforms it again");
        // ARC-SCRIPT-3942: the item whose use script runs transforms into an item (installed: 1198).
        if (TransformsItemInUse(obj)) return ItemTransformRefusal(request) is { } itemWhy ? Not(itemWhy) : null;
        if (IsPc(obj) || obj.Map != _shownMap || CarriedFromAway(obj) || Row(obj) is not { Type: NpcType }) return Not("only an NPC of the shown map");
        if (AlreadyDestroyed(obj)) return Not("the NPC is destroyed already");
        if (DestroyPointRefusal(obj) is { } scriptWhy) return Not(scriptWhy);
        var item = ItemOfCreature(request);
        if (item is null && _world?.Critter(request.Value) != true) return Not("no critter prototype and no item prototype the session can create");
        if (Place(obj) is not { } cell) return Not("it has no tile");
        if (_world!.Vitals(obj.Code) is not { } vitals) return Not("its hit points and fatigue are unknown: the shares cannot be carried");
        if (vitals.MaxHitPoints <= 0 || vitals.MaxFatigue <= 0) return Not("a maximum of 0: the original divides by it without a guard (0x4AB400)");
        if (item is null && TransformPercents(vitals) is not (100, 100) && _world.CarryVitals is null) return Not("its hit points or fatigue are below full and the viewer's life cannot carry the shares");
        if (TransformDestroyRefusal(obj, cell) is { } dropWhy) return Not($"the session would refuse the destroy's drops ({dropWhy})");
        if ((item is not null ? _session.QueryCreateGroundItemRefusal(item.Kind, new SessionMapId(_shownMap), cell)
            : _session.QueryCreateObjectRefusal(SessionCreatedKind.Critter, request.Value + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), cell)) is { } why) return Not($"the session would refuse it ({why})");
        return null;
    }

    // ARC-SCRIPT-3942: whether the object is the item whose use script runs now.
    private bool TransformsItemInUse(ScrObjectRef obj) => _usedItem is { } used && used.Equals(obj);

    // ARC-SCRIPT-3942 (ledger TZ58-TZ60; 0x447220 case 0x28, 0x43CCA0, 0x4617F0): why the item in use cannot become an item of the prototype, or null. Modelled: the hero's own
    // undamaged generic item into a generic item prototype with no get or insert-item script (installed: 1198, 15087 into 15088).
    private string? ItemTransformRefusal(ScrObjectStateRequest request)
    {
        var obj = request.Object;
        if (_itemUser is not null) return "only an item the hero uses";
        if (_world?.Item(request.Value) is not { } made) return "no item prototype the session can create";
        if (made.Scripts.Any(script => script.Point is SessionScriptPoint.Get or SessionScriptPoint.InsertItem)) return "the new item has a get or insert-item script";
        // The original gives the new item the old one's hit-point percentage (0x4AB400); the share of a damaged item is not carried here.
        if (Row(obj) is { } row && Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields is { } fields && SessionItemConditions.FromCombatFields(fields) is { } baseline
            && _session.QueryItemCondition(obj.Code, baseline) is { Damage: > 0 })
            return "the item is damaged: its hit-point share is not carried to the new item";
        return _session.ItemTransformRefusal(obj.Code, made.Kind, ItemScripts) is { } why ? $"the session would refuse it ({why})" : null;
    }

    // ARC-SCRIPT-3942 (ledger TZ58, TZ59): the old item leaves the hero's list and is destroyed (its remove-item script runs), then the new item is inserted as any created one
    // (0x4617F0: get and insert-item scripts, weight, the first free grid place; refused, it lies on the hero's tile). ItemTransformRefusal planned it. Returns the made item.
    private ScrObjectRef? ApplyItemTransform(ScrObjectStateRequest request)
    {
        var removed = _session.DestroyTransformedItem(_session.Version, request.Object.Code, ItemScripts);
        if (removed.Disposition == GameSessionDisposition.Rejected) return null;
        _removalMessages.AddRange(removed.Messages);
        if (GiveHeroPrototypeItem(request.Value, InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck) is not { Disposition: not GameSessionDisposition.Rejected, Item: { } item } made) return null;
        LastCreatedItem = made;
        _removalMessages.AddRange(made.Messages);
        return new ScrObjectRef(_shownMap, item);
    }

    // ARC-SCRIPT-3941: whether the object is a critter the session created and still holds.
    private bool CreatedCritter(ScrObjectRef obj) => _session.QueryCreatedObject(obj.Code) is { Kind: SessionCreatedKind.Critter };

    // ARC-SCRIPT-3941: the destroy of a created critter (0x43CCA0): the session removes it, dropping its invulnerable items on its cell and unlinking it, and ends its goal runs (0x423FF0); the hosts then end its spell runs (0x459740). False: refused, nothing done.
    private bool RemoveCreatedCritter(ScrObjectRef critter, CellCoord? cell)
    {
        var removed = _session.DestroyCreatedObject(_session.Version, critter.Code, cell, ItemScripts);
        if (removed.Disposition == GameSessionDisposition.Rejected) return false;
        _removalMessages.AddRange(removed.Messages);
        _world?.ObjectDestroyed(critter);
        return true;
    }

    // ARC-SCRIPT-3941: why the session would refuse the destroy of the old object of a transform: a map NPC is destroyed by a map change, a created critter by its removal.
    private GameSessionFailure? TransformDestroyRefusal(ScrObjectRef old, CellCoord cell) => _session.QueryCreatedObject(old.Code) is not null
        ? _session.DestroyCreatedObjectRefusal(old.Code, cell, ItemScripts)
        : _session.DestroyMapNpcRefusal(new SessionMapId(old.Map), old.Code, cell, ItemScripts);

    // ARC-SCRIPT-2506 (F2): the hit-point and fatigue percentages of the old NPC, current × 100 / maximum truncated (0x4AB400, 0x4AB430), each capped at 100 (a higher one carries no damage).
    private static (int HitPoints, int Fatigue) TransformPercents(AreaScriptVitals vitals) =>
        ((int)Math.Min(100, vitals.HitPoints * 100L / vitals.MaxHitPoints), (int)Math.Min(100, vitals.Fatigue * 100L / vitals.MaxFatigue));

    /// <summary>
    /// ARC-SCRIPT-2506 (ledger TI5, F3, 0x43D530): the damage a transform sets on the new critter so it holds the old one's percentages: <c>(100 - percent) * maximum / 100</c> for hit points, at most maximum - 1 (the new critter never starts dead), and for fatigue the
    /// same without that clamp (a fatigue share can leave the new critter out cold). A percentage of 100 or more carries no damage (a negative damage is not stored).
    /// </summary>
    public static (int HitPoints, int Fatigue) TransformDamage(int hitPointPercent, int maxHitPoints, int fatiguePercent, int maxFatigue) =>
        ((int)Math.Clamp((100L - hitPointPercent) * maxHitPoints / 100, 0, Math.Max(0, maxHitPoints - 1)),
         (int)Math.Clamp((100L - fatiguePercent) * maxFatigue / 100, 0, Arcanum.Simulation.Combat.LifeLimits.MaxAmount));

    /// <summary>ARC-SCRIPT-2440 (ledger TI5): the critter the last <see cref="ApplyTransform"/> made (test and smoke seam; null before any).</summary>
    public SessionCreatedObject? LastTransformed { get; private set; }

    /// <summary>
    /// ARC-SCRIPT-2440, ARC-SCRIPT-2506 (ledger TI5; <see cref="TransformRefusal"/> planned it): the transform of a placed NPC, in the original's order: the new critter of the prototype's file is created on the old one's tile (a failure ends the action, nothing
    /// else happens) and told to the host (<see cref="AreaScriptWorld.CritterMade"/>), it takes the old NPC's percentages, the old NPC's destroy script runs (a refusal keeps the old NPC and the made critter stands, F6), then the old NPC is destroyed (its leader
    /// links and, for a follower of the PC, its place in the party go; the invulnerable items drop on its tile). Returns the made object, or null when something refused: the made critter then goes again, so a refusal never leaves two of them.
    /// </summary>
    internal ScrObjectRef? ApplyTransform(ScrObjectStateRequest request, bool keepRemovalLines = false)
    {
        LastTransformed = null;
        var old = request.Object;
        if (TransformsItemInUse(old)) return ApplyItemTransform(request);
        var cell = Place(old)!.Value;
        // The plan's vitals may have moved since (an earlier request of the run): read again, refuse on any that cannot carry.
        if (_world?.Vitals(old.Code) is not { MaxHitPoints: > 0, MaxFatigue: > 0 } oldVitals) return null;
        var percents = TransformPercents(oldVitals);
        var item = ItemOfCreature(request);
        string made;
        if (item is not null)
        {
            // A creature becomes its item: it lies where the creature stood and is never put into a pack.
            if (LayItemOfCreature(item, cell, percents.HitPoints) is not { } laid) return null;
            made = laid;
        }
        else
        {
            if (_session.CreateObject(_session.Version, SessionCreatedKind.Critter, request.Value + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), cell).Object is not { } critter) return null;
            LastTransformed = critter;
            made = critter.Entity;
            _world.CritterMade(made);
        }
        // ARC-SCRIPT-2519 (TI5c, F2, 0x502880 and 0x502930): the made critter takes the old object's art rotation, read now while the old NPC stands. Steamwoven keeps a critter's facing as its recorded place (npc.pos: the AI host
        // stands a created critter there when it hosts it and a save keeps it), written once nothing can take the critter away again. A follower's facing goes over too (0x447E89 has no follower test, ARC-RENDER-5886).
        // An item's picture has no rotation (0x502880 answers none for its art class).
        var facing = item is null ? _world.NpcFacing(old.Code) : null;
        void CarryFacing() { if (facing is { } turned) _session.RecordNpcPlace(_session.Version, new SessionMapId(_shownMap), made, cell, turned); }
        // The old NPC stays on any refusal below: the made critter goes again (the host's sync of it is the viewer's own, as for any created critter that is destroyed).
        ScrObjectRef? Undo()
        {
            if (item is not null) _session.DestroyLyingItem(_session.Version, made);
            else _session.DestroyCreatedObject(_session.Version, made, scripts: ItemScripts);
            LastTransformed = null;
            return null;
        }
        // The earlier requests and the creation may have used the session's budgets since the plan: asked again before anything else applies.
        if (TransformDestroyRefusal(old, cell) is not null) return Undo();
        if (item is null && percents is not (100, 100) && _world.CarryVitals?.Invoke(made, percents.HitPoints, percents.Fatigue) != true) return Undo();
        // F6: the old object's destroy script runs first; a return of 0 keeps it (the creation stands either way), a run that could not apply leaves everything as it was.
        if (Slot(old, ScrPoint.Destroy) is { Script: > 0 })
        {
            AreaScriptedUse ran;
            _inTransform.Add(old);
            try { ran = RunDestroyPoint(old.Code, _lastRules ?? _session.Rules.Scripts); }
            finally { _inTransform.Remove(old); }
            if (!AnswerStands(ran)) return Undo();   // ARC-SCRIPT-4378: a run refused after a line applied is not undone: its own answer stands
            if (DyingStops(ran)) { CarryFacing(); return new ScrObjectRef(_shownMap, made); }
        }
        // F5: a follower of the PC leaves the party (the same forced leave as a disband, NS1); an NPC's leader and followers are unlinked by the session's destroy.
        if (FollowsPc(old))
        {
            var left = _session.LeaveParty(_session.Version, old.Code, new PartyLeave(Force: true));
            if (left.Disposition == GameSessionDisposition.Rejected && left.Failure != GameSessionFailure.InvalidCompanion) return Undo();
        }
        // ARC-SCRIPT-2880: the lines the removal scripts of the dropped items print join a run of this host (ARC-SCRIPT-3915); the talk host has no run to join them to (it shows none of a transform's).
        var removalMark = _removalMessages.Count;
        var refusedDestroy = CreatedCritter(old) ? !RemoveCreatedCritter(old, cell)
            : NotedRemoval(_session.DestroyMapNpc(_session.Version, new SessionMapId(old.Map), old.Code, cell, leaveLeaders: true, scripts: ItemScripts)).Disposition == GameSessionDisposition.Rejected;
        if (!keepRemovalLines) _removalMessages.RemoveRange(removalMark, _removalMessages.Count - removalMark);
        if (refusedDestroy) return Undo();
        // A removed created critter told the hosts itself (RemoveCreatedCritter).
        if (SessionCreatedObject.KindOf(old.Code) != SessionCreatedKind.Critter) NpcDestroyed(old);
        // The AI host lets the created critter go now: a round's next pass, in this very frame, would else find it on its tile and not in the session.
        else _world.TransformMade(made);
        CarryFacing();
        return new ScrObjectRef(_shownMap, made);
    }

    // ARC-SCRIPT-3563: the kinds the dialog host plans and applies itself (damage, heal, attack and cast through the use host's AI path with its own checks, give spell mastery by the speaker's advancement); a transform has its own plan and step.
    private static bool TalkHostPlans(ScrObjectStateChange change) => change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable or ScrObjectStateChange.HealHitPoints
        or ScrObjectStateChange.Attack or ScrObjectStateChange.CastSpell or ScrObjectStateChange.GiveSpellMastery;
}
