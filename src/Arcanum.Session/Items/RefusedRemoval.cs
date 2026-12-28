namespace Arcanum.Session;

/// <summary>
/// The removal of an item whose hand-over in a dialog was refused, from the list of whoever gave it, before it is destroyed or laid down: the original makes both through 0x466E00 → 0x467860 (ledger R6488-1, R6504-1).
/// </summary>
/// <param name="Holder">Whom the item's spells fire on: the hero's caster id or the follower.</param>
/// <param name="Triggerer">The triggerer of the item's scripts.</param>
internal sealed record RefusedRemoval(string Item, string Holder, string Triggerer, bool Worn, bool WieldOff, bool RemoveOwn, int Complexity)
{
    /// <summary>Whether the worn record says that the item has item spells.</summary>
    internal bool Marked { get; init; }
    /// <summary>Whether a step took the item from its giver.</summary>
    internal required Func<bool> Gone { get; init; }
    internal required Action TakeOff { get; init; }
    /// <summary>What the removal marks on the giver before its last script, or null.</summary>
    internal Action? Unlisted { get; init; }
    /// <summary>The follower that gives the item, or null for the hero.</summary>
    internal string? Npc => Holder == SessionSpellCaster.Hero ? null : Holder;
    internal bool Scripted => WieldOff || RemoveOwn;

    /// <summary>
    /// The steps in the original's order: the item's spell runs end, a worn item's unwear fires, it leaves its slot, wield off (25), the drop fires, the giver is marked, remove item (28). The item stays in the giver's list
    /// until the caller ends it. False when a step took the item away or the hero to another map (<paramref name="moved"/>): nothing is left to end.
    /// The original unlinks the item before these steps, so a script of them that destroys it starts no second removal (<paramref name="marks"/>: the items being removed, the ones a script asked to destroy meanwhile);
    /// <paramref name="destroyed"/> then tells the caller to destroy it, wherever it was to lie.
    /// </summary>
    internal bool Leaves(NpcTakeSpells spells, Func<bool> moved, Action revise, Action<int> run, (ISet<string> Removing, ISet<string> Asked) marks, out bool destroyed)
    {
        marks.Removing.Add(Item);
        try { return Steps(spells, moved, revise, run); }
        finally
        {
            marks.Removing.Remove(Item);
            destroyed = marks.Asked.Remove(Item);
        }
    }

    private bool Steps(NpcTakeSpells spells, Func<bool> moved, Action revise, Action<int> run)
    {
        bool Lost() => moved() || Gone();
        var fired = spells.BeforeMove();
        if (fired && Lost()) return false;
        if (Worn && (fired || Scripted))
        {
            TakeOff();
            revise();
        }
        if (WieldOff)
        {
            run(SessionScriptPoint.WieldOff);
            if (Lost()) return false;
        }
        spells.AfterWieldOff(destroyed: false);
        if (fired && Lost()) return false;
        Unlisted?.Invoke();
        if (!RemoveOwn) return true;
        run(SessionScriptPoint.RemoveItem);
        return !Lost();
    }
}
