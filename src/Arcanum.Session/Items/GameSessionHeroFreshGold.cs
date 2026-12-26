using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-2910 (ledger TQ19, NT1, GM1; exe 0x464830 → 0x4617F0 → 0x461810 → 0x466640): the get (4) and insert-item (21) scripts of the gold pile a hero without one is given. Contract: docs/world/inventory-runtime.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    // The runs of the hero's new gold pile between the get script, which ran at its line, and the end of the insert (the pile's scripts are its prototype's array; the pile has no entity of its own yet: it answers as the fixed
    // SessionHeroGrid.GoldEntity while they run). The pile's insert-item script runs at its line after the move (EndFreshHeroGold), ARC-SCRIPT-4449, ledger IAT27.
    private sealed record FreshHeroGold(ItemScriptRuns Runs, bool Declined, bool HasInsert);

    // Whether the hero's new gold pile would run a script (its prototype's get or insert-item).
    private bool FreshHeroGoldScripted()
    {
        if (_inventory.Gold != 0) return false;
        var before = _pendingMade;
        _pendingMade = (SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind);
        try { return InheritedSlot(SessionHeroGrid.GoldEntity, SessionScriptPoint.Get) is not null || InheritedSlot(SessionHeroGrid.GoldEntity, SessionScriptPoint.InsertItem) is not null; }
        finally { _pendingMade = before; }
    }

    // A refusal after the new pile's get script applied at its line: what the script did stays (IE1, GateKept).
    private InventoryMutationResult FreshRefused(FreshHeroGold? pile, InventoryMutationResult refusal) => pile is not null ? GateKept(pile.Runs, refusal) : refusal;

    /// <summary>
    /// A hero that holds no gold pile is given a new gold object (the fresh insert path of the original makes it and moves it in), so its prototype's get (4) script runs first with the hero as the triggerer, before the insert check; an answer that skips the default
    /// refuses the insert (the pile stays on the hero's tile, as for a grid with no place). A hero that holds a pile grows it and runs nothing (ARC-SCRIPT-2909, ledger TQ19: the original raises an existing pile's quantity directly and creates no object). Null when the call makes no new pile or the prototype has neither point;
    /// a refusal when the prototype has one and there is no <paramref name="scripts"/> host (<see cref="GameSessionFailure.ItemScriptUnsupported"/>) or a run the session cannot apply.
    /// ARC-SCRIPT-4649: for a <paramref name="salePayment"/> (the sold item already moved) a get run the session cannot apply does not refuse: the coins are given and <see cref="EndFreshHeroGold"/> names the failure.
    /// </summary>
    private (InventoryMutationResult? Refusal, FreshHeroGold? Pile) BeginFreshHeroGold(ISessionItemScriptHost? scripts, bool salePayment = false)
    {
        if (_inventory.Gold != 0) return (null, null);
        var before = _pendingMade;
        _pendingMade = (SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind);
        try
        {
            var hasGet = InheritedSlot(SessionHeroGrid.GoldEntity, SessionScriptPoint.Get) is not null;
            var hasInsert = InheritedSlot(SessionHeroGrid.GoldEntity, SessionScriptPoint.InsertItem) is not null;
            if (!hasGet && !hasInsert) return (null, null);
            if (scripts is null) return (RejectItem(GameSessionFailure.ItemScriptUnsupported), null);
            var runs = new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [SessionHeroGrid.GoldEntity] = 0 });
            var declined = false;
            if (hasGet)
            {
                var gate = runs.Run(SessionScriptPoint.Get, SessionHeroGrid.GoldEntity, SessionEventKinds.PlayerEntity, null);
                ThrowIfDisposed();
                if (runs.Failure != GameSessionFailure.None && !salePayment) return (GateKept(runs, RejectItem(runs.Failure)), null);
                declined = gate?.Outcome == ScrOutcome.SkipDefault;
            }
            return (null, new(runs, declined, hasInsert));
        }
        finally { _pendingMade = before; }
    }

    /// <summary>
    /// ARC-SCRIPT-4449 (ledger IAT27): the new pile's insert-item script (21) runs at its line once the coins are in (in the hero's list, or the pile lies on the ground and none runs), reading what the move and the get script did;
    /// the runs end whole or keep what applied (IAD4). Otherwise the move's result with the new pile's runs, lines and insert-item answer after the source pile's own.
    /// </summary>
    private InventoryMutationResult EndFreshHeroGold(InventoryMutationResult result, FreshHeroGold? pile, bool taken)
    {
        if (pile is null) return result;
        ScrRunResult? run = null;
        if (taken && pile.HasInsert && pile.Runs.Failure == GameSessionFailure.None)
        {
            var before = _pendingMade;
            _pendingMade = (SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind);
            try { run = pile.Runs.Run(SessionScriptPoint.InsertItem, SessionHeroGrid.GoldEntity, SessionEventKinds.PlayerEntity, null); }
            finally { _pendingMade = before; }
        }
        ThrowIfDisposed();
        var planned = pile.Runs.Changes;
        var failure = pile.Runs.FinishAtLine();
        ThrowIfDisposed();
        if ((pile.Runs.AppliedAtLine || planned) && _revision != long.MaxValue) Revise();
        ForgetHeroGoldSlots();
        return WithFreshHeroGold(result with { Failure = result.Failure != GameSessionFailure.None ? result.Failure : failure, Version = Version }, pile, run);
    }

    // The move's result with the new pile's runs, lines and insert-item answer after the source pile's own.
    private static InventoryMutationResult WithFreshHeroGold(InventoryMutationResult result, FreshHeroGold? pile, ScrRunResult? insertRun) => pile is null ? result
        : result with { Scripts = [.. result.Scripts, .. pile.Runs.Runs], Messages = [.. result.Messages, .. pile.Runs.Messages], InsertScript = result.InsertScript ?? insertRun, DeclinedBy = pile.Declined ? SessionScriptPoint.Get : result.DeclinedBy };
}
