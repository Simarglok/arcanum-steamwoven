using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-2900 (ledger IE3, TQ20; exe read 0x464830, 0x4658E0 → 0x43CCA0 → 0x466E00 → 0x467860): the remove-item script (28) of a gold pile or ammunition stack a spend or a move empties, through the host's standing item script host
/// (<see cref="StandingItemScripts"/>) when the call was given none. Contract: docs/world/inventory-runtime.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    // The item script host of a call: the one it was given, else the standing one (a host that throws counts as none). Standing says the runs' lines go to ItemRunOutput, not to the call's result.
    private ISessionItemScriptHost? ResolveItemScripts(ISessionItemScriptHost? given, out bool standing)
    {
        standing = false;
        if (given is not null) return given;
        try { var host = StandingItemScripts?.Invoke(); standing = host is not null; return host; }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(StandingItemScripts))) { standing = false; return null; }
    }

    // The lines and eye candy of the runs a standing host made go to the host once the change is applied; a sink that throws leaves the change whole.
    private void DeliverStanding(ItemScriptRuns? runs)
    {
        if (runs is null || ItemRunOutput is not { } sink || runs.Messages.Count == 0 && runs.EyeCandies.Count == 0) return;
        try { sink(runs.Messages, runs.EyeCandies); }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(ItemRunOutput))) { }
    }

    // The script points the session knows of an item a holder keeps (an ammunition stack, an assembly's component): its seed row's in any attached map, and the slots kept or inherited.
    private IReadOnlyList<int> HeldItemPoints(string entity)
    {
        SessionItemFacts? facts = null;
        foreach (var seed in _inventory.Seeds.Values)
            if (seed.Items.TryGetValue(entity, out var row)) { facts = row.Facts; break; }
        return KnownScriptPoints(entity, facts);
    }

    // The hero's gold pile as the removal sees it: the counter's one pile, with the script points its prototype's array gives.
    private IReadOnlyList<int> HeroGoldPoints() => KnownScriptPoints(SessionHeroGrid.GoldEntity, null);

    // The hero's gold pile is the session's counter under one fixed entity, not a made object (the owner's ARC-UI-090 model), so while its events run it answers as the gold object it is: the item's slots read through its prototype's array (ARC-SCRIPT-2910's way).
    private T WithHeroGoldObject<T>(Func<T> body)
    {
        var before = _pendingMade;
        _pendingMade = (SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind);
        try { return body(); }
        finally { _pendingMade = before; }
    }

    // The counter's pile keeps no slots of its own (a part left after a payment loses the ones its insert-item run wrote: a limit of the counter model, as for a new pile's).
    private void ForgetHeroGoldSlots() => _inventory.ForgetScriptSlots(SessionHeroGrid.GoldEntity);

    /// <summary>
    /// ARC-SCRIPT-2853 (exe read, ledger PI1, VP6, TQ19; 0x461AB0 → 0x441980): the host's drop script (attachment point 5) of an item that a critter drops through a critical, an arm hit or a spell's weapon drop, asked after the drop's distance is drawn and before the no-drop check:
    /// the holder is the triggerer, the item the attachee. <see cref="SessionDropScriptAnswer.SkipDefault"/> refuses the drop (<see cref="SessionCriticalStepOutcome.Refused"/>, the item stays), <see cref="SessionDropScriptAnswer.NotModelled"/> leaves it unapplied
    /// (<see cref="SessionCriticalStepOutcome.ScriptUnsupported"/>). The host may write the session (a version it moved is followed). A host that throws counts as not modelled. None set: an item with a drop script stays unapplied, as before. The body decay's drop runs no drop script (0x463860, ledger VP24).
    /// </summary>
    public Func<SessionDropScriptRequest, SessionDropScriptAnswer>? DropScript { get; set; }

    /// <summary>
    /// ARC-SCRIPT-2856 (exe read 0x467860, ledger PI2, VP1, TQ20): the host's item script context of an NPC as the wearer of the item event scripts its worn item's removal runs (<see cref="SessionNpcWieldScripts"/>: the item script host, the NPC's life target and
    /// stored stats; null when the host does not know the NPC). A critter drop (a critical, an arm hit, a spell's weapon block) of an NPC's worn item that has a wield-off (25) or remove-item (28) script runs them with the NPC as the triggerer through it and applies their
    /// changes with the drop; with none set, or for a script the session cannot apply, the item stays (<see cref="SessionCriticalStepOutcome.ScriptUnsupported"/>).
    /// </summary>
    public Func<string, SessionNpcWieldScripts?>? NpcWearerScripts { get; set; }

    /// <summary>
    /// ARC-SCRIPT-2886 (exe read 0x467860, ledger PI2, VP11, TQ20): the host's item script host of the hero as the wearer of the item event scripts its worn item's removal runs (null when the host has none). A critical drop of the hero's worn item (a critical, an arm hit,
    /// a spell's weapon block) with a wield-off (25) or remove-item (28) script runs them with the hero as the triggerer through it and applies their changes with the drop; with none set, or for a script the session cannot apply, the item stays
    /// (<see cref="SessionCriticalStepOutcome.ScriptUnsupported"/>). Printed lines and eye candy go to <see cref="ItemRunOutput"/>.
    /// </summary>
    public Func<ISessionItemScriptHost?>? HeroWearerScripts { get; set; }

    /// <summary>
    /// ARC-SCRIPT-2900 (exe read 0x467860, ledger IE3, TQ20): the host's standing item script host, for the item events a session call runs when its caller gave it no script host of its own: the remove-item script (28) of the gold pile or ammunition stack a spend or a move empties
    /// (the shot, the cell payment, the assembly's component, a script's ammunition use, the hero's coins paid to an NPC) and the insert-item script (21) of a pile or stack a move takes from. A call that is given a host uses it; with none given and none set here, a scripted pile or stack
    /// is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), never emptied with the script skipped. The runs' printed lines and eye candy of a call that used this host go to <see cref="ItemRunOutput"/> after the change is applied (not into the call's result, which its caller
    /// never asked for them). Null for none; a host that throws counts as none.
    /// </summary>
    public Func<ISessionItemScriptHost?>? StandingItemScripts { get; set; }

    /// <summary>ARC-SCRIPT-2856: where the host takes the printed lines and the eye candy requests of the item scripts a drop's removal ran (<see cref="NpcWearerScripts"/>), after their changes are applied; the drop's results carry no such lines.</summary>
    public Action<IReadOnlyList<SessionScriptMessage>, IReadOnlyList<Arcanum.Scripting.Scr.ScrEyeCandy>>? ItemRunOutput { get; set; }
}
