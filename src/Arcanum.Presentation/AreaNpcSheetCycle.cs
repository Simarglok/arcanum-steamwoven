using Arcanum.Session;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-3364 (ledger CHW28): the follower cycle of the NPC sheet (0x55B0E0 over the steppers 0x45E4F0 and 0x45E590): one step in the hero's follower array, wrapping at either end. No follower of the array is
/// skipped for what it is or does (the barter window's cycle, <see cref="AreaBarterCycle"/>, skips the ones that cannot talk). A waiting follower is outside the array: it is not stepped to and its own sheet has no arrows.
/// </summary>
public static class AreaNpcSheetCycle
{
    /// <summary>The step over the session's party: a follower the session's death mark names is left out by its entity, on whatever map its home is, and so is one with no sheet here (<paramref name="hasSheet"/>).</summary>
    public static string? Step(GameSessionOwner session, string shown, bool next, Func<string, bool> hasSheet)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(hasSheet);
        return Step(session.QueryParty(), shown, next, entity => !session.QueryNpcDead(entity) && hasSheet(entity));
    }

    /// <summary>The follower the sheet of <paramref name="shown"/> switches to (<paramref name="next"/>: the right arrow, else the left one), or null when it stays: the arrows are then not shown.</summary>
    /// <param name="inArray">Whether a follower of the session's order is in the original's array now and has a sheet: the original takes a dead one out at its death (CW12), the session keeps it in its order.</param>
    public static string? Step(SessionPartyState party, string shown, bool next, Func<string, bool> inArray)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(inArray);
        return AreaBarterCycle.Step([.. party.Followers.Select(follower => follower.Entity).Where(inArray)], shown, next, static _ => true);
    }
}
