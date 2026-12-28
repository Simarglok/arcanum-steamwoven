using Arcanum.Session;
using Arcanum.Simulation.Sound;

namespace Arcanum.World;

/// <summary>
/// The item sounds of a move that leaves the place the item came from (ledger R5762-1 and ARC-UI-6260): between two holders, onto the ground, by the use icon and on the bet box.
/// A move within one holder is <see cref="AreaInventoryDrag.ReleaseSounds"/>. Rules only: the client plays what they name.
/// </summary>
public static class AreaItemMoveSounds
{
    /// <summary>
    /// Whether the release itself plays the held item's drop sound, once and whatever comes of the move: the original plays it with the transfer, on success and on refusal alike (0x578EA0), or with the put
    /// back that goes before a refusal, a steal attempt, a count question or a bet (0x575770). Not for the moves within one holder, whose sound follows from the result, nor for the use icon, whose
    /// thrown item is lifted silently.
    /// </summary>
    public static bool AtRelease(AreaInventoryDropKind kind) => kind is AreaInventoryDropKind.Take or AreaInventoryDropKind.Give or AreaInventoryDropKind.Buy or AreaInventoryDropKind.Sell
        or AreaInventoryDropKind.Plant or AreaInventoryDropKind.Gamble or AreaInventoryDropKind.DropToGround
        or AreaInventoryDropKind.TakeWear or AreaInventoryDropKind.BuyWear or AreaInventoryDropKind.SellWear;

    /// <summary>Whether a right release that moves an item to the other side at once sounds (the pickup sound of its lift, then the drop sound): not when the receiving side's insert check refuses it, which the original
    /// asks before the lift (0x573850); a script's refusal comes after it.</summary>
    public static bool QuickMove(InventoryMutationResult? result) => result is not { Failure: GameSessionFailure.InsertRefused, DeclinedBy: null };

    /// <summary>The sound of coins or ammunition that a count sent to the ground or onto the game cursor, after the drop sound of the release: the drop sound for coins (0x5790DC), the pickup sound for
    /// ammunition (0x579232).</summary>
    public static ItemSoundAction Counted(SessionItemType type) => type == SessionItemType.Ammo ? ItemSoundAction.Pickup : ItemSoundAction.Drop;

    /// <summary>Whether a release on the use icon puts the item back with its drop sound, before the use and whatever comes of it: always but for a usable item whose use is a throw, which in the own window goes onto
    /// the game cursor silently.</summary>
    public static bool UseIcon(AreaItemUseFacts? facts, bool ownWindow) => !ownWindow || facts is not { CanUseBox: true, UseIsThrow: true };

    /// <summary>Whether a settled bet plays the drop sound again: the item won moves to the hero (0x579B60, 0x579422); a lost bet moves nothing, and won ammunition is silent.</summary>
    public static bool WonBet(bool won, SessionItemType? type) => won && type is not (null or SessionItemType.Ammo or SessionItemType.Gold);

    /// <summary>
    /// Whether an item that leaves the game cursor unthrown plays its drop sound, once: every way back of the original ends in the put back (0x575770) or, for a teleport, its reinsert (0x575930), which play it. Silent are the ways that are none: another
    /// game took this one's place (the reset 0x5721D0 only empties the cursor; <paramref name="sameGame"/> false), the hero lost the item meanwhile (<paramref name="heroHolds"/> false), and the default throw's weapon, which was never lifted
    /// from the hand (<paramref name="defaultThrow"/>).
    /// </summary>
    public static bool CursorPutBack(bool sameGame, bool heroHolds, bool defaultThrow) => sameGame && heroHolds && !defaultThrow;
}
