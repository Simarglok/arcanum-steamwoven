using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-2855 (ledger NT1, AM4, audit TQ19): the insert-item script (point 21) of the pile a gold or ammunition move takes from. Contract: docs/world/inventory-runtime.md, docs/research/ledger/items.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    // What the insert-item script of a moved pile came to: Failure is the refusal of the move (None: go on), Runs the runs that applied at their lines (null: the pile has no insert-item script).
    private readonly record struct PileInsert(GameSessionFailure Failure, ItemScriptRuns? Runs,
        Func<InventoryMutationResult, InventoryMutationResult>? Line = null, Func<InventoryMutationResult, InventoryMutationResult>? Kept = null, HashSet<string>? Gone = null, string? RemovedFrom = null)
    {
        internal static readonly PileInsert None = new(GameSessionFailure.None, null);

        /// <summary>The result of the committed move with the script's runs. ARC-SCRIPT-4449 (ledger IAT27): the insert-item run (21) already ran at its line, before the move (the original's order); the removal (28) runs now, after the pile left its holder.</summary>
        internal InventoryMutationResult Result(InventoryMutationResult moved) => Line is null ? moved : Line(moved);

        /// <summary>A refusal after the run: what the run applied stays (<see cref="GateKept"/>), also on the refusal's result.</summary>
        internal InventoryMutationResult Refused(InventoryMutationResult refusal) => Kept is null ? refusal : Kept(refusal);
    }

    /// <summary>
    /// ARC-SCRIPT-2855 (ledger NT1, AM4, the gold and ammunition-unit moves of the original): a move of coins or ammunition units that has a destination fires the insert-item event (21) on the source pile first, with the destination as the triggerer and the
    /// pile as the attachee, before the pile is changed; the answer cannot refuse. The pile's script is the one its seed row lists, or for a made or kit pile its slot or prototype array; the host answers for the shown map's rows, so a pile with the point on another map's row, or without a
    /// <paramref name="scripts"/> or standing host, is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), as is a run the session cannot apply (the move is refused; a barter sale's payment, made after the sold item moved, is paid instead and names the failure, ARC-SCRIPT-4649; an emptied pile's removal (28) is then not run, IAD4). The run applies at its line here, whatever map is shown (ARC-SCRIPT-4627), and the
    /// caller ends it after the move (<see cref="PileInsert.Result"/>). A pile without the point is no run at all.
    /// </summary>
    private PileInsert RunPileInsert(ISessionItemScriptHost? scripts, string pile, string triggerer, bool npcTriggerer, string? removedFrom = null, bool probe = false) => RunPileInserts(scripts, [pile], triggerer, npcTriggerer, removedFrom, probe);

    /// <summary>The same for several piles one move takes from, in order (the barter window's opening takes every gold pile of the merchant's container): one run set, so a later run reads what the earlier ones did; the answer kept is the last run's.</summary>
    private PileInsert RunPileInserts(ISessionItemScriptHost? scripts, IReadOnlyList<string> piles, string triggerer, bool npcTriggerer, string? removedFrom = null, bool probe = false, bool stepwise = false)
    {
        bool MadeHas(string pile, int point) => PileMadeHas(pile, point);
        bool Scripted(string pile, int point) => PileHas(pile, point);
        // ARC-SCRIPT-2879 (ledger IE3, TQ20; exe read 0x464830, 0x4658E0 → 0x43CCA0 → 0x467860): a pile the move empties (removedFrom: the holder it leaves, the triggerer of the removal) is destroyed, and the removal runs its remove-item script (28) with
        // the holder as the triggerer, after the insert-item event (the destroy script, point 2, comes between and is not run). The same run set, so the removal reads what the insert-item run did.
        var scripted = piles.Where(pile => Scripted(pile, SessionScriptPoint.InsertItem) || removedFrom is not null && Scripted(pile, SessionScriptPoint.RemoveItem)).ToArray();
        if (scripted.Length == 0) return PileInsert.None;
        // ARC-SCRIPT-2900: a call given no host runs through the standing one (null: refused, as before).
        scripts = ResolveItemScripts(scripts, out var standing);
        bool Shown(string pile, int point) => !Scripted(pile, point) || MadeHas(pile, point) || _inventory.Seeds.TryGetValue(_actor.Map, out var shown) && SeedHas(shown, pile, point);
        if (scripts is null || scripted.Any(pile => !Shown(pile, SessionScriptPoint.InsertItem) || removedFrom is not null && !Shown(pile, SessionScriptPoint.RemoveItem))) return new(GameSessionFailure.ItemScriptUnsupported, null);
        // ARC-SCRIPT-4449 (ledger IAT27), ARC-SCRIPT-4627: the runs apply every effect group at its line. The original runs the source pile's insert-item (21) before the pile is changed (0x464830, 0x4658E0), then destroys an emptied pile (the removal runs 28 once it left its holder).
        return probe ? PileInsert.None : PileAtLine(scripts, standing, scripted, triggerer, npcTriggerer, removedFrom, stepwise);
    }

    private static bool SeedHas(InventoryDomain.Seed seed, string pile, int point) => seed.Items.TryGetValue(pile, out var row) && row.Facts.HasScript(point);

    // A made or kit pile has no seed row: its script is the slot it was written or the array of its prototype (the session's slots, InheritedSlot).
    private bool PileMadeHas(string pile, int point) => _inventory.ScriptSlots.ContainsKey((pile, point)) || InheritedSlot(pile, point) is not null;

    private bool PileHas(string pile, int point) => _inventory.Seeds.Values.Any(seed => SeedHas(seed, pile, point)) || PileMadeHas(pile, point);

    /// <summary>
    /// ARC-SCRIPT-4449: the destroy of a pile a move emptied. The pile's remove-item script (28, the holder as the triggerer) runs at its line first, after the move's other changes and while the pile still has the prototype its script is read through
    /// (a limit: the pile is still listed in its holder while it runs, the original unlinks it first); the hero's counter pile is not destroyed, only its run is made; the destroy then follows whatever the run did (a script never undoes the move, IAD4).
    /// </summary>
    private void DestroyPile(PileInsert insert, string pile)
    {
        if (insert is { Line: not null, RemovedFrom: { } holder, Runs: { Failure: GameSessionFailure.None } runs } && !PileGone(insert, pile) && PileHasAt(pile, SessionScriptPoint.RemoveItem))
            PileStep(runs, SessionScriptPoint.RemoveItem, pile, holder, KnownNpc(holder), insert.Gone!);
        if (pile != SessionHeroGrid.GoldEntity && !PileGone(insert, pile)) DestroyObject(pile);
    }

    // The insert-item (21) and the removal (28) of one pile of a stepwise run (the barter window's opening), at their lines.
    private void PileLineInsert(PileInsert insert, string pile, string triggerer)
    {
        if (insert.Runs is { Failure: GameSessionFailure.None } runs && PileHasAt(pile, SessionScriptPoint.InsertItem)) PileStep(runs, SessionScriptPoint.InsertItem, pile, triggerer, npcTriggerer: true, insert.Gone!);
    }

    private void PileLineRemoval(PileInsert insert, string pile, string holder)
    {
        if (insert.Runs is { Failure: GameSessionFailure.None } runs && PileHasAt(pile, SessionScriptPoint.RemoveItem) && !insert.Gone!.Contains(pile)) PileStep(runs, SessionScriptPoint.RemoveItem, pile, holder, KnownNpc(holder), insert.Gone!);
    }

    // ARC-SCRIPT-4449: a pile whose own insert-item script destroyed it at its line: the move does not write it again.
    /// <summary>
    /// ARC-SCRIPT-4473 (ledger IAT32): the end of a move whose destination object was refused after the source was changed (the original changes the source first): the move stands as made (Changed, one revision) with the refusal's failure
    /// named, and the source's runs end as they do for a finished move.
    /// </summary>
    private InventoryMutationResult SourceMovedRefusal(PileInsert insert, InventoryMutationResult refusal)
    {
        if (_revision != long.MaxValue) Revise();
        var ended = insert.Result(refusal with { Disposition = GameSessionDisposition.Changed, Version = Version });
        return ended with { Failure = ended.Failure != GameSessionFailure.None ? ended.Failure : refusal.Failure };
    }

    private static bool PileGone(PileInsert insert, string pile) => insert.Gone?.Contains(pile) == true;

    // The run of one point of a pile at its line; the hero's counter pile answers as the gold object it is while it runs.
    // A pile whose own script destroyed it at its line is noted in gone: the move does not write it again and its removal does not run (the original's destroy returns at once, 0x43CCA0).
    private ScrRunResult? PileStep(ItemScriptRuns runs, int point, string pile, string triggerer, bool npcTriggerer, HashSet<string> gone)
    {
        runs.NpcTriggerer = npcTriggerer;
        var run = pile == SessionHeroGrid.GoldEntity ? WithHeroGoldObject(() => runs.Run(point, pile, triggerer, null)) : runs.Run(point, pile, triggerer, null);
        if (pile != SessionHeroGrid.GoldEntity && IsItemDestroyed(pile)) gone.Add(pile);
        return run;
    }

    private bool PileHasAt(string pile, int point) => pile == SessionHeroGrid.GoldEntity ? WithHeroGoldObject(() => PileHas(pile, point)) : PileHas(pile, point);

    /// <summary>
    /// ARC-SCRIPT-4449 (ledger IAT27): the runs of a pile move. The insert-item script (21) of a source pile runs now, applying every effect group at its line, with nothing of the move made (as the original's gold and ammunition moves run it, ledger IAT27); the caller then makes the move
    /// and <see cref="PileInsert.Result"/> runs the removal (28) of a pile the move emptied (after it left its holder) and ends the runs (<see cref="ItemScriptRuns.FinishAtLine"/>). A refusal after lines applied keeps them (<see cref="GateKept"/>). With <paramref name="stepwise"/> (several piles:
    /// the barter window's opening, whose original loop finishes each pile before it looks for the next) the caller steps each pile's 21 and 28 itself with <see cref="PileStep"/> and ends with <see cref="PileAtLineEnded"/>.
    /// </summary>
    private PileInsert PileAtLine(ISessionItemScriptHost scripts, bool standing, string[] scripted, string triggerer, bool npcTriggerer, string? removedFrom, bool stepwise)
    {
        var runs = new ItemScriptRuns(this, scripts, _actor.Map.RuntimeMap, scripted.ToDictionary(pile => pile, _ => 0, StringComparer.Ordinal)) { WearerOnly = true, NpcTriggerer = npcTriggerer };
        ScrRunResult? last = null;
        var gone = new HashSet<string>(StringComparer.Ordinal);
        InventoryMutationResult Kept(InventoryMutationResult refusal)
        {
            var kept = GateKept(runs, refusal);
            if (standing) DeliverStanding(runs);
            return kept with { Scripts = [.. refusal.Scripts, .. kept.Scripts], Messages = standing ? refusal.Messages : [.. refusal.Messages, .. kept.Messages] };
        }
        InventoryMutationResult Line(InventoryMutationResult moved)
        {
            var ended = PileAtLineEnded(runs, standing, moved, last);
            if (scripted.Contains(SessionHeroGrid.GoldEntity)) ForgetHeroGoldSlots();
            return ended;
        }
        if (!stepwise)
            foreach (var pile in scripted)
            {
                if (!PileHasAt(pile, SessionScriptPoint.InsertItem)) continue;
                last = PileStep(runs, SessionScriptPoint.InsertItem, pile, triggerer, npcTriggerer, gone) ?? last;
                if (runs.Failure != GameSessionFailure.None) break;
            }
        ThrowIfDisposed();
        return new(runs.Failure, runs, Line: Line, Kept: Kept, Gone: gone, RemovedFrom: stepwise ? null : removedFrom);
    }

    /// <summary>ARC-SCRIPT-4449: the end of the runs of a pile move: collected requests are checked and committed, a run refused after lines applied keeps them and the move (IAD4), the revision moves when a line applied after the move's.</summary>
    private InventoryMutationResult PileAtLineEnded(ItemScriptRuns runs, bool standing, InventoryMutationResult moved, ScrRunResult? insertRun)
    {
        var planned = runs.Changes;
        var failure = runs.FinishAtLine();
        ThrowIfDisposed();
        if ((runs.AppliedAtLine || planned) && _revision != long.MaxValue) Revise();
        if (standing) DeliverStanding(runs);
        return moved with { Failure = failure, Version = Version, InsertScript = insertRun ?? moved.InsertScript, Scripts = [.. moved.Scripts, .. runs.Runs], Messages = standing ? moved.Messages : [.. moved.Messages, .. runs.Messages] };
    }
}
