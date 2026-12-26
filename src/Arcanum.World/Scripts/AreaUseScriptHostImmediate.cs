// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;
using Arcanum.Session;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    // ARC-SCRIPT-4090 (ledger NSC1, IAR1-IAR3): the options of an object-point run of this host. Its adjust reaction toward the PC applies inside the action, as the
    // original's (0x4C0DE0), so the get reaction of a later line reads it (installed: the dying script 2866 through 1961 line 29). Only an examine probe keeps
    // every effect collected; every run of this host, the item use included (IAT19), uses ImmediateRun.
    /// <summary>ARC-SCRIPT-4370 (ledger IAT17): the options of an object-point run of the plain points (use, trap use, examine, catching thief, caught thief, will KOS, leader sleeping, danger, combat pass, leader killing, unlock, raise) as one immediate run:
    /// every effect group applies at its line through this host's own paths, in action order, and <paramref name="scope"/> goes to <see cref="Finish"/> as <c>immediate:</c>. ARC-SCRIPT-4371 (IAT18): the points whose finish nests a death or break script (dying, bust, destroy point, taking damage, hit, critical hit, miss, drop, critter hits) use it too; ARC-SCRIPT-4372 (IAT19): so does the item use (`RunItemUse`); the session-level item host is not this host's.</summary>
    private ScrRunOptions ObjectImmediateRun(ScrRuleProfile rules, out ImmediateScope scope, ScrObjectRef attachee)
    {
        scope = new ImmediateScope(_removalMessages.Count);
        // ARC-SCRIPT-4382: a run of another object than the item in use, begun inside an item use (the dying or destroy script of a neighbour a line killed), has no item in use or user while its own lines apply; Finish gives them back.
        if (_itemUse is { } inUse && attachee != inUse)
        {
            scope.OuterItem = (_itemUse, _itemUser, _usedItem);
            (_itemUse, _itemUser, _usedItem) = (null, null, null);
        }
        return ImmediateRun(rules, scope);
    }

    /// <summary>ARC-SCRIPT-4358: what one immediate run (heartbeat, new-sector, tile, sector, slide) of this host keeps apart from the others, so a run nested in it (a script an at-line request raised) cannot take or leak its failure: where its
    /// remove-item lines start, and the first request that was planned but failed to apply at its line (the run is refused at its finish, the request is not collected again).</summary>
    internal sealed class ImmediateScope(int removalFrom)
    {
        public int RemovalFrom { get; } = removalFrom;
        public object? Failed { get; set; }
        /// <summary>ARC-SCRIPT-4377: the reason the applier gave for the request that failed at its line, when it gave one.</summary>
        public string? FailedWhy { get; set; }
        /// <summary>Whether anything of the run applied at its line (a refused run then still stores its own slot, see Finish).</summary>
        public bool Applied { get; set; }
        /// <summary>ARC-SCRIPT-4382: the item in use and its user of the run this one is nested in, which the host cleared at its start (<see cref="ObjectImmediateRun"/>).</summary>
        public (ScrObjectRef? Item, ScrObjectRef? User, ScrObjectRef? Used)? OuterItem { get; set; }
    }

    // ARC-SCRIPT-4093 (ledger IAT7-IAT10): the options of a heartbeat, tile, sector or new-sector run. As the dialog and deferred-call runs' (ARC-SCRIPT-4092), it also applies a fade (103) and a make follow (21)
    // inside the action, so a later line reads the jumped clock and the new follower. Every other effect stays collected for Finish. The run is entered from the frame thread only (ScrEngineThread).
    private ScrRunOptions ImmediateRun(ScrRuleProfile rules, ImmediateScope scope, ScrAdmissionSet? admission = null, Action<SessionExperienceAward>? addAward = null, Func<ScrFade, bool>? fadeAtAction = null) => new()
    {
        Rules = Remember(rules), Admission = admission ?? Admission, ApplyAtAction = request => ApplyAtActionOrFollow(request, scope),
        ApplyFadeAtAction = fade => scope.Failed is null && AppliedAtLine(fadeAtAction?.Invoke(fade) ?? ScrEffectApplier.ApplyFadeAtAction(_session, fade, _outputs), scope),
        ApplyCreationAtAction = creation => CreatedAtLine(creation, scope),
        ApplyStateAtAction = fragment => StateAtLine(fragment, scope, addAward ?? _awards.Add),
        ApplySlotAtAction = write => SlotAtLine(write, scope),
        ApplyCallAtAction = call => CallAtLine(call, scope),
        ApplyWorldAtAction = change => WorldAtLine(change, scope),
    };

    /// <summary>ARC-SCRIPT-4369 (ledger IAT16): the options of a dialog or dialog call run of the dialog host (<see cref="AreaScriptHost.RunOptions"/>) as one immediate run of this host: every effect group the earlier parts moved
    /// applies at its line through this host's paths, with the dialog host's own experience award list and fade output. <paramref name="scope"/> tells the dialog host's finish what failed and what applied; it ends the run with <see cref="EndTalkRun"/>.</summary>
    internal ScrRunOptions TalkRun(ScrRuleProfile rules, ScrAdmissionSet admission, Action<SessionExperienceAward> addAward, Func<ScrFade, bool> fadeAtAction, out ImmediateScope scope)
    {
        scope = new ImmediateScope(_removalMessages.Count);
        return ImmediateRun(rules, scope, admission, addAward, fadeAtAction);
    }

    /// <summary>ARC-SCRIPT-4369: the dialog host shows no remove-item line, so the lines the run's destroys at their line (and its finish) noted leave the long-lived list, as a use run's finish takes its own.</summary>
    internal void EndTalkRun(ImmediateScope scope)
    {
        if (_removalMessages.Count > scope.RemovalFrom) _removalMessages.RemoveRange(scope.RemovalFrom, _removalMessages.Count - scope.RemovalFrom);
    }

    /// <summary>ARC-SCRIPT-4380 (ledger IAT22): the options of an item event's run of the session-level item host (<see cref="AreaItemScriptHost.BeginImmediateRun"/>) as one immediate run of this host, the item the script is attached to the item in use (a destroy of it
    /// leaves the hero's list as the use run's does): every effect group applies at its line through this host's paths, in action order. Dispose ends it (the lines a destroy noted are not kept here, the item host shows its own).</summary>
    internal ISessionImmediateItemRun BeginItemRun(ScrRuleProfile rules, ScrAdmissionSet admission, ScrObjectRef item, Action<SessionExperienceAward> addAward, string? npcHolder = null) => new ItemEventRun(this, rules, admission, item, addAward, npcHolder);

    private sealed class ItemEventRun : ISessionImmediateItemRun
    {
        private readonly AreaUseScriptHost _host;
        private readonly ImmediateScope _scope;
        private readonly ScrObjectRef? _useBefore, _userBefore, _usedBefore;

        public ItemEventRun(AreaUseScriptHost host, ScrRuleProfile rules, ScrAdmissionSet admission, ScrObjectRef item, Action<SessionExperienceAward> addAward, string? npcHolder)
        {
            _host = host;
            _scope = new ImmediateScope(host._removalMessages.Count);
            Options = host.ImmediateRun(rules, _scope, admission, addAward);
            (_useBefore, _userBefore, _usedBefore) = (host._itemUse, host._itemUser, host._usedItem);
            host._itemUse = host._usedItem = item;
            // ARC-SCRIPT-4396 (IV47): an item an NPC holds destroys itself through the NPC's own removal (its remove-item script 28 with the NPC as the triggerer), as the NPC's own use does.
            host._itemUser = npcHolder is null ? null : new ScrObjectRef(item.Map, npcHolder);
        }

        public ScrRunOptions Options { get; }
        public bool Applied => _scope.Applied;
        public bool Failed => _scope.Failed is not null;
        /// <summary>ARC-SCRIPT-4377: the applier's reason for the request that failed at its line, when it gave one.</summary>
        public string? FailedWhy => _scope.FailedWhy;

        // ARC-SCRIPT-4671: what the run left collected is applied as it ends, before the move's next run, with no item in use (as the viewer's own
        // take applies a hand-up): that guard is for a move made while a use run applies, and would drop a destroy the run's check admitted.
        public void ApplyHandUps()
        {
            if (!_host._session.HasItemScriptHandUps) return;
            var mine = (_host._itemUse, _host._itemUser, _host._usedItem);
            (_host._itemUse, _host._itemUser, _host._usedItem) = (null, null, null);
            try
            {
                _host.ApplyItemScriptHandUps();
                _host.HasItemHandUpOutputs = true;
            }
            finally { (_host._itemUse, _host._itemUser, _host._usedItem) = mine; }
        }

        public void Dispose()
        {
            _host.EndTalkRun(_scope);
            (_host._itemUse, _host._itemUser, _host._usedItem) = (_useBefore, _userBefore, _usedBefore);
        }
    }

    // ARC-SCRIPT-4357, ARC-SCRIPT-4675 (ledger IAT11, IAT52): every object state of these runs applies at its line, planned as one request by the same ObjectStateRefusal the finish uses and applied
    // by the same ApplyObjectState, so the scripts it raises (dying, destroy, bust) run inside the action, before the next line (NSC1). A request the host cannot plan is collected, and the finish
    // refuses the run as before. A transform is never applied here: the finish makes the new object (ARC-SCRIPT-3915).
    // Once a request of the run failed at its line the run is refused at its finish: nothing later is offered an apply (it is collected and left unapplied with the rest of the refused run).
    private bool ApplyAtActionOrFollow(ScrObjectStateRequest request, ImmediateScope scope) =>
        scope.Failed is null && request.Change != ScrObjectStateChange.Transform && ObjectStateRefusal([], [request], out var plans) is null && ApplyAtLine(request, plans, scope);

    private static bool AppliedAtLine(bool applied, ImmediateScope scope)
    {
        scope.Applied |= applied;
        return applied;
    }

    // A request the host planned but whose apply failed may have run its raised scripts and changed state: it is not collected again (the finish would repeat it), the run is refused at its finish.
    private bool ApplyAtLine(ScrObjectStateRequest request, ObjectChangePlans? plans, ImmediateScope scope)
    {
        scope.Applied = true;
        if (!ApplyObjectState(request, plans)) scope.Failed ??= request;
        return true;
    }

    // ARC-SCRIPT-4358 (IAT12, PG1): a create object applies at its line through the creation path the finish uses (Creatable plans it, ApplyCreations makes it and notes it for the viewer), so a later line reads the new object. Planned
    // alone, against the state the earlier lines left (the finish plans the run's creations together against the state before them).
    private bool CreatedAtLine(ScrCreateRequest request, ImmediateScope scope)
    {
        if (scope.Failed is not null) return false;
        if (Creatable([request]) is not null) { RefusedRequest = null; return false; }
        scope.Applied = true;
        if (!ApplyCreations([request])) scope.Failed ??= request;
        return true;
    }

    // ARC-SCRIPT-4359 (IAT13): the flag, variable, story, quest, rumor, blessing and gold writes of these runs apply at their line, one write as a one-write ScrEffects through the applier the finish uses (blessing rules checked first, as the
    // finish checks them before anything applies); a blessing the rules do not resolve is not applied (the interpreter collects it and the finish refuses the run). A write that began and failed refuses the run at its finish.
    private bool StateAtLine(ScrEffects fragment, ImmediateScope scope, Action<SessionExperienceAward> addAward)
    {
        if (scope.Failed is not null || !AreaScriptStory.BlessingRulesResolve(_session, fragment, IsPc, BlessingEffects)) return false;
        // ARC-SCRIPT-4360 (IAT14): an add effect or a remove effect is planned by the finish's own check and applied by its applier; one the host cannot take is collected and refuses the run at its finish.
        if (fragment.EffectChanges.Count > 0 && EffectChangeRefusal(fragment.EffectChanges) is not null) { RefusedRequest = null; return false; }
        scope.Applied = true;
        var why = ScrEffectApplier.ApplyState(_session, fragment, IsPc, addAward, BlessingEffects, AdjustNpcStat, QuestGiverReaction) ?? ScrEffectApplier.ApplyEffectChanges(_session, fragment, IsPc, EffectDefinition, NpcEffectTarget);
        if (why is not null && scope.Failed is null) (scope.Failed, scope.FailedWhy) = (fragment, why);
        return true;
    }

    // ARC-SCRIPT-4672 (IAT54): a deferred call joins the session's queue at its line, and a sector or generator toggle is written there, each through the applier the finish uses.
    // A toggle the finish would refuse stays collected; a write that began and failed refuses the run at its finish.
    private bool CallAtLine(ScrCallRequest call, ImmediateScope scope)
    {
        if (scope.Failed is not null) return false;
        scope.Applied = true;
        if (ScrEffectApplier.ApplyCalls(_session, [call]) is { } why) (scope.Failed, scope.FailedWhy) = (call, why);
        return true;
    }

    private bool WorldAtLine(ScrWorldRequest change, ImmediateScope scope)
    {
        if (scope.Failed is not null) return false;
        if (ObjectStateRefusal([change], [], out _) is not null) { RefusedRequest = null; return false; }
        scope.Applied = true;
        if (!ScrEffectApplier.ApplyWorldChanges(_session, [change], _shownMap)) scope.Failed = change;
        return true;
    }

    // ARC-SCRIPT-4359 (IAT13): the slot of another object's point a call script ex callee, a change script or a dialog action stored, written at its line as the finish writes it (the same unkept check first: a slot this host does not keep is
    // left collected and the finish refuses the run).
    private bool SlotAtLine(ScrWriteback write, ImmediateScope scope)
    {
        if (scope.Failed is not null || SlotUnkept(write)) return false;
        scope.Applied = true;
        // ARC-SCRIPT-4373: a slot of the thrown item goes through its own writer, as the finish's.
        if (IsThrownItemSlot(write) ? !WriteThrownSlot(write, _thrown!.Item, write.Point, _thrown.LoadedAt(write.Point))
            : write.Attachee is not { } owner || !WriteObjectSlot(write, owner)) scope.Failed ??= write;
        return true;
    }

    private bool SlotUnkept(ScrWriteback w) => IsThrownItemSlot(w) ? !CanKeepThrownItemSlot(w) : w.Source != ScrSource.Object || w.Attachee is not { } owner
        || Row(owner) is not { } held || !KeepsSlot(held, w.Point) || WriteBaseline(held, owner.Code, w.Point) is null;
}
