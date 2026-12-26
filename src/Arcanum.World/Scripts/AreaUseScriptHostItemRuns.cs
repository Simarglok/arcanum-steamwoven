// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// ARC-SCRIPT-3567, ARC-SCRIPT-3586: applies what the item runs the session committed left for the host (<see cref="GameSessionOwner.TakeItemScriptHandUps"/>) through the shared applier, into this host's
    /// outputs and creations, where the viewer takes them with a use run's. The host calls it in the frame the move was made in.
    /// </summary>
    public void ApplyItemScriptHandUps()
    {
        foreach (var handUp in _session.TakeItemScriptHandUps())
            if (ScrEffectApplier.ApplyItemHandUp(_session, handUp, IsPc, obj => _session.QueryPcLeader(obj.Code) is not null || FollowsPc(obj) ? Pc : null,
                    obj => StandsHere(obj) ? AdvancementOf(obj) : null, CreateFromItemRun, ApplyItemObjectStates, ApplyItemSkillUse, ApplyItemTeleports, _outputs) is { } why)
                ScrRefusalRecord.Shared.RejectEffects(0, ScrPoint.Use, "session-item", "an item run's handed-up effects: " + why);
    }

    // ARC-SCRIPT-3587: the thrown item whose run's effects this host applies now (null otherwise): its landing tile, which places it for a creation next to it, and the object-state requests the thrown-item host carries out itself.
    // It stays set during runs nested in the apply (a destroy point), whose requests would have to read like the thrown run's own to be taken for them.
    private ThrownApply? _thrown;

    private sealed class ThrownApply(ScrObjectRef item, CellCoord tile, IReadOnlySet<ScrObjectStateRequest> own, Func<ScrObjectStateRequest, bool> apply, Func<int, ScrSlot?> loadedAt, Func<bool> destroyScript)
    {
        public ScrObjectRef Item => item;
        public ScrSlot? LoadedAt(int point) => loadedAt(point);
        public bool HasDestroyScript => destroyScript();
        public CellCoord Tile => tile;
        public bool Owns(ScrObjectStateRequest request) => own.Contains(request);
        public bool Apply(ScrObjectStateRequest request) => apply(request);
        public bool Reached { get; set; }
    }

    /// <summary>
    /// ARC-SCRIPT-3587 (slice 2i of epic #3523): checks and applies the effects of a thrown item's hit or miss run (<see cref="AreaThrownItemScripts"/>) as a use run's, through the shared applier and this host's per-request path: every request is
    /// checked before anything applies. <paramref name="own"/> holds the object-state requests the caller planned and carries out itself through <paramref name="applyOwn"/>, in action order with the others; a creation next to
    /// <paramref name="item"/> is placed at <paramref name="tile"/>. ARC-SCRIPT-3646 (ledger TZ1, 0x441980): the item's own local flags and counters are written back after the effects (<paramref name="loaded"/> is the loaded element of a map item at the run's point),
    /// unless the run destroyed or transformed the item (the original writes them onto the destroyed object); a destroy of the item itself is applied when it has no destroy script (<paramref name="destroyScript"/>). A teleport of the hero is recorded after the run applied (TT20).
    /// <c>Started</c> is whether the apply began: a result that is no success then left the earlier steps applied.
    /// </summary>
    internal (AreaScriptedUse Result, bool Started) ApplyThrownRun(ScrRunResult run, ScrObjectRef item, CellCoord tile, IReadOnlySet<ScrObjectStateRequest> own, Func<ScrObjectStateRequest, bool> applyOwn,
        ScrSlot? loaded, Func<int, ScrSlot?> loadedAt, bool destroyScript, ThrownImmediate? immediate = null)
    {
        if (_content is null)
        {
            ScrRefusalRecord.Shared.RejectEffects(run.Script ?? 0, run.Point, ScrRefusalRecord.CurrentHost, "no script content");
            return (new(AreaScriptedUseOutcome.ContentUnavailable, null, [], run, $"script {run.Script}: no script content"), false);
        }
        var thrown = new ThrownApply(item, tile, own, applyOwn, loadedAt, () => destroyScript);
        var previous = _thrown;
        _thrown = thrown;
        try
        {
            var finished = Finish(run, teleport => ItemTeleportRefusal([teleport]), writeback => WriteThrownSlot(writeback, item, run.Point, loaded), item, immediate: immediate?.Scope);
            // Only a run that ended the item keeps its landing cell: an item that lives on may move and end elsewhere.
            if (_session.IsItemDestroyed(item.Code)) _thrownCells[item.Code] = tile;
            if (finished is { Outcome: AreaScriptedUseOutcome.Teleport, Teleport: { } hero }) _world!.RequestHeroTeleport!(hero);
            return (finished, thrown.Reached || immediate?.Scope.Applied == true);
        }
        finally { _thrown = previous; }
    }

    /// <summary>ARC-SCRIPT-4373 (ledger IAT20): a thrown item's run as one immediate run of this host. <see cref="Options"/> go to the dispatcher: every effect group the earlier parts moved applies at its line through this host's own paths (the thrown item's destroy of itself, its slots and the like read
    /// <see cref="ThrownApply"/>, set from here until <see cref="Dispose"/>), in action order, up to the run's transform (40), which stays collected, so every later object state, creation, slot, fade and follow is too (a story or flag write still applies at its line) and the thrown-item host applies it with the made critter, as before. <see cref="Scope"/> goes to
    /// <see cref="ApplyThrownRun"/>, which finishes the run with it. Without script content here the options are plain (the apply then refuses the run, nothing applied).</summary>
    internal sealed class ThrownImmediate : IDisposable
    {
        private readonly Action _restore;
        internal ThrownImmediate(ScrRunOptions options, ImmediateScope scope, Action restore) => (Options, Scope, _restore) = (options, scope, restore);
        public ScrRunOptions Options { get; }
        public ImmediateScope Scope { get; }
        public void Dispose() => _restore();
    }

    // ARC-SCRIPT-4373 (review nit): a run that ends before its finish (an unreadable script, a host that could not answer) leaves the remove-item lines of its at-line destroys in the long-lived list: they go with the run, as a finish's do.
    private void TrimRemovals(int from)
    {
        if (_removalMessages.Count > from) _removalMessages.RemoveRange(from, _removalMessages.Count - from);
    }

    /// <summary>ARC-SCRIPT-4373: starts the immediate run of a thrown item (<see cref="ThrownImmediate"/>). <paramref name="destroyScript"/> reads the item's destroy slot as it stands when asked (a change script of the run may write one before the destroy).</summary>
    internal ThrownImmediate BeginThrownRun(ScrObjectRef item, CellCoord tile, Func<int, ScrSlot?> loadedAt, Func<bool> destroyScript, ScrRuleProfile rules, ScrAdmissionSet admission)
    {
        var previous = _thrown;
        var scope = new ImmediateScope(_removalMessages.Count);
        if (_content is null) return new ThrownImmediate(new ScrRunOptions { Rules = rules, Admission = admission }, scope, () => { });
        _thrown = new ThrownApply(item, tile, new HashSet<ScrObjectStateRequest>(), _ => false, loadedAt, destroyScript);
        return new ThrownImmediate(ImmediateRun(rules, scope, admission), scope, () => { _thrown = previous; TrimRemovals(scope.RemovalFrom); });
    }

    /// <summary>ARC-SCRIPT-3657 (ledger TZ2): one object-state request of a thrown run on the critter its transform made, bound to it: checked now, over the state the earlier steps left, and applied through the one per-request path.
    /// <c>Why</c> names a request this host cannot apply, which is left out; <c>Ok</c> is false when the session refused the apply.</summary>
    internal (bool Ok, string? Why) ApplyMadeRequest(ScrObjectStateRequest request) =>
        ObjectStateRefusal([], [request], out var plans) is { } why ? (true, why) : (ApplyObjectState(request, plans), null);

    /// <summary>ARC-SCRIPT-3657: checks and applies the other effects of a thrown run that name the critter <paramref name="made"/> by its transform (<see cref="ScrEffects.SplitByName"/>, rebound to it), after the run's own were applied.</summary>
    internal AreaScriptedUse ApplyThrownTail(ScrRunResult tail, ScrObjectRef made) => Finish(tail, teleport => ItemTeleportRefusal([teleport]), _ => true, made);

    // ARC-SCRIPT-3646: where each thrown item that its run, applied by this host, destroyed or transformed had landed (<see cref="CellOf"/>).
    private readonly Dictionary<string, CellCoord> _thrownCells = new(StringComparer.Ordinal);

    // ARC-SCRIPT-3646 (ledger TZ1, 0x441980 → 0x4F01D0): the changed header of the run goes back to the item. After a destroy or a transform the original writes it to the destroyed object, so nothing reads it. A made or kit item, and one
    // the session already keeps a slot of, takes it in the session's item slots; a map item as map changes against its loaded element, as a use run keeps an object's slot.
    private bool WriteThrownSlot(ScrWriteback writeback, ScrObjectRef item, int? point, ScrSlot? loaded)
    {
        if (writeback.Source != ScrSource.Object || writeback.Attachee != item || writeback.Point != point) return false;
        if (_session.IsItemDestroyed(item.Code)) return true;
        if (_session.QueryPrototypeItemKind(item.Code) is not null || _session.QueryItemScriptSlot(item.Code, writeback.Point) is not null)
            return _session.StoreItemScriptSlot(_session.Version, new(item.Code, writeback.Point, writeback.Slot.Script, writeback.Slot.LocalFlags, writeback.Slot.Counters)).Disposition != GameSessionDisposition.Rejected;
        return loaded is { } element && _session.ApplyChanges(_session.Version, null, SlotEdits(item, writeback.Point, writeback.Slot, element)).Disposition != GameSessionDisposition.Rejected;
    }

    // ARC-SCRIPT-3658 (ledger TZ14): a slot of the thrown item itself that a call script ex or change script of its run wrote, at any point: kept where its own header write-back is kept, and lost with a destroyed item.
    private bool IsThrownItemSlot(ScrWriteback write) => _thrown is { } thrown && write.Source == ScrSource.Object && write.Attachee == thrown.Item;
    private bool CanKeepThrownItemSlot(ScrWriteback write) => _session.IsItemDestroyed(_thrown!.Item.Code) || _session.QueryPrototypeItemKind(_thrown.Item.Code) is not null
        || _session.QueryItemScriptSlot(_thrown.Item.Code, write.Point) is not null || KeptAsMapChanges(write.Point) && _thrown.LoadedAt(write.Point) is not null;

    /// <summary>ARC-SCRIPT-3646: the slot of a map item at a point as the session's map changes left it over its loaded element <paramref name="loaded"/>.</summary>
    internal ScrSlot LyingItemSlot(ScrObjectRef item, int point, ScrSlot loaded) => OverMapChanges(item, point, loaded);

    // ARC-SCRIPT-3597: the object states of a handed-up item run, applied by the shared step through this host's one per-request path. The move itself is applied now (and the shown map may be another one), so each request is checked
    // again just before it applies, over the state the earlier ones left: one that cannot apply any more is left out and noted, and the others still apply. The lines the item scripts of its item actions printed wait for the viewer.
    private string? ApplyItemObjectStates(IReadOnlyList<ScrObjectStateRequest> states)
    {
        string? left = null;
        var from = _removalMessages.Count;
        var applied = ScrEffectApplier.ApplyObjectStates(states, request =>
        {
            if (ItemObjectStateRefusal([request], out var plans) is not { } why) return ApplyObjectState(request, plans);
            left ??= why;
            return true;
        });
        _itemHandUpLines.AddRange(_removalMessages.GetRange(from, _removalMessages.Count - from));
        _removalMessages.RemoveRange(from, _removalMessages.Count - from);
        return applied ? left : "the session refused an object state";
    }

    /// <summary>ARC-SCRIPT-3597: the first object-state request of an item move's runs this host cannot apply, named; null when every one can be.</summary>
    internal string? ItemObjectStateRefusal(IReadOnlyList<ScrObjectStateRequest> states) => ItemObjectStateRefusal(states, out _);

    private string? ItemObjectStateRefusal(IReadOnlyList<ScrObjectStateRequest> states, out ObjectChangePlans? plans)
    {
        plans = null;
        // A move made while an item's use run applies must not borrow that run's destroy of the item in use: the hand-up is applied later, with no item in use.
        return _itemUse is { } used && states.Any(request => request.Change == ScrObjectStateChange.Destroy && request.Object == used)
            ? $"destroy of {used.Code}, the item in use, is not modelled in an item move"
            : ObjectStateRefusal([], states, out plans);
    }

    /// <summary>ARC-SCRIPT-3598: the first use item with skill request (79) of an item move's runs this host cannot start, named; null when every one can be (<see cref="SkillUseRefusal(IReadOnlyList{ScrSkillUse})"/>, as for a use run).</summary>
    internal string? ItemSkillUseRefusal(IReadOnlyList<ScrSkillUse> uses) => SkillUseRefusal(uses);

    // ARC-SCRIPT-3598: one request of a handed-up item run, checked again just before it starts (the move is applied now).
    private string? ApplyItemSkillUse(ScrSkillUse use)
    {
        if (SkillUseRefusal([use]) is { } why) return why;
        StartSkillUse(use);
        return null;
    }

    /// <summary>
    /// ARC-SCRIPT-3598 (TT20): why the teleports of an item move's runs cannot be recorded, or null. The original's slot holds one request whoever makes it, so the hero's together with another object's is not told apart (as in a use run and a talk
    /// run); the hero's goes through <see cref="AreaScriptWorld.HeroTeleportRefusal"/>, an NPC's through <see cref="NpcTeleportRefusedBecause"/>.
    /// </summary>
    internal string? ItemTeleportRefusal(IReadOnlyList<ScrTeleport> teleports)
    {
        var heroAsked = teleports.Any(t => IsPc(t.Object));
        if (heroAsked && teleports.Any(t => !IsPc(t.Object))) return "a move that teleports the hero and another object is not modelled";
        foreach (var teleport in teleports)
            if (!heroAsked) { if (NpcTeleportRefusedBecause(teleport) is { } npcWhy) return npcWhy; }
            else if (_world?.HeroTeleportRefusal is not { } hero || _world.RequestHeroTeleport is null) return "a teleport of the hero is not modelled here";
            else if (hero(teleport) is { } heroWhy) return heroWhy;
        return null;
    }

    // ARC-SCRIPT-3598: the teleports of one handed-up item run, checked again and recorded in action order: the hero's as the map transfer (a pending one drops it, TR4), an NPC's in the session's change-of-place slot.
    private string? ApplyItemTeleports(IReadOnlyList<ScrTeleport> teleports)
    {
        if (ItemTeleportRefusal(teleports) is { } why) return why;
        foreach (var teleport in teleports)
            if (IsPc(teleport.Object)) _world!.RequestHeroTeleport!(teleport);
            else RequestNpcTeleport(teleport);
        return null;
    }

    /// <summary>ARC-SCRIPT-4671: whether an item run's hand-ups were applied as the run ended, so the outputs they left (lines, awards, floats,
    /// schematics, creations, sounds) wait here for the viewer, which clears it as it takes them.</summary>
    public bool HasItemHandUpOutputs { get; set; }
}
