namespace Arcanum.Simulation.Items;

/// <summary>
/// The two item rule settings of owner decision D8 (contract docs/world/rule-modes.md): <see cref="Steamwoven"/> (the
/// original with the recorded fixes, the default) and <see cref="Original"/> (the retail 1.0.7.4 behaviour). Each switch is
/// a behaviour of the original game confirmed in its executable (verification ledger) that the owner decided to change. The
/// profile holds no state, so it may change between any two item decisions.
/// </summary>
public sealed record ItemRuleProfile
{
    /// <summary>Stable setting name, <c>steamwoven</c> or <c>original</c>; a profile changed with <c>with</c> is a custom mix
    /// and should get its own name.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Ledger TC7: the repair quote starts from the PC's sale price, which already scales with <c>current / maximum</c>, and
    /// then multiplies by <c>damage / maximum</c>, so damage counts twice: a badly damaged item is nearly free to repair and the
    /// dearest is half damaged, as the retail executable does (0x578760). Steamwoven quotes from the undamaged sale price, so
    /// the cost grows with the damage (owner decision 2026-10-20).
    /// </summary>
    public bool RepairQuoteCountsDamageTwice { get; init; }

    /// <summary>
    /// Ledger AM6 (AMA5): a container's stack of an ammunition type (the cell, gold and ammunition lookups 0x465870 and 0x4647D0) is
    /// looked up by passing the raw prototype number where a prototype handle is compared, so it is never found: a device in a
    /// container has no cells, as the retail executable does. Steamwoven finds the container's first stack of the type in its list
    /// (owner decision 2026-10-21, ARC-TECHNOLOGY-009; the ammunition lookups, cells included; gold is not modelled).
    /// </summary>
    public bool ContainerStackLookupFails { get; init; }

    /// <summary>
    /// Ledger WEA1 (WE7): units of gold or ammunition that merge into a stack the critter holds enter no list, so the encumbrance level is
    /// not recalculated (the insertion 0x466640 returns before 0x45F820, and the unit move 0x4658E0 grows a held stack without it): the
    /// level's effects and fatigue timer lag the weight until the next recalculation, as the retail executable does. Steamwoven recalculates
    /// when a held stack grows in place (owner decision 2026-10-28, ARC-WORLD-087).
    /// </summary>
    public bool EncumbranceLagsOnStackMerge { get; init; }

    /// <summary>
    /// Ledger GH1..GH4 (GH8, ARC-DEV-4901): a critter's gold is the stack its field 0xE8 names, with no look in its own list and no parent check
    /// (the finder 0x4647D0, the amount 0x464780, the spend and add 0x464830), so two NPCs whose handle names one stack share it for every amount,
    /// pay and receive path. The installed data holds six such NPCs (Ashbury five, Tarant one); the handle is repaired only by a real gold insert
    /// into the critter. Steamwoven reads each NPC's own list (a gameplay quirk fixed in Steamwoven, owner rule 2026-10-28).
    /// </summary>
    public bool StaleGoldHandleSharesStack { get; init; }

    /// <summary>
    /// Ledger IWA1 (IW13): a worn item moved to another wear slot (a ring between the two ring slots) passes the insert check of the
    /// same-holder move (0x5788C0 → 0x466510), which asks for a free slot in the grid although the item never enters it, so with a full
    /// grid the ring silently stays where it was, as the retail executable does. Steamwoven moves it without the room test (a gameplay
    /// bug fixed in Steamwoven, owner rule 2026-10-28, ARC-UI-019).
    /// </summary>
    public bool WornMoveNeedsRoom { get; init; }

    /// <summary>
    /// Ledger RK2 (VP68, VPG5): the restock delay is 12 hours plus the original generator's one 15-bit draw (0..32,767 ms), because the
    /// range draw 0x4CEF00 takes one 15-bit value modulo the width (RK11) where 0x4640C0 asks for 43,200,000..86,400,000 ms: a restock
    /// always comes 12 hours plus at most 32.8 seconds after it was scheduled, as the retail executable does. Steamwoven keeps the
    /// intended 12 to 24 hours (a gameplay bug fixed in Steamwoven, owner decision 2026-11-12, ARC-WORLD-1300, issue #1300).
    /// </summary>
    public bool RestockDelayIsNarrow { get; init; }

    /// <summary>
    /// Ledger IS5 (ARC-UI-1731, 0x573850 with the quotes 0x5786C0 and 0x578760): the item repair and identify windows keep the price of the
    /// last <em>quoted</em> item in one global (0x681440, -1 after an open and after each payment) and a refused quote (an item already
    /// identified, an item with nothing to repair, a broken item for a repairer who is not a master) writes nothing, so after quoting
    /// item A (a rest of the pointer), a click on a refused item B runs the service on B (which changes nothing) and the hero pays A's price. The
    /// retail executable does that (owner rule 2026-10-28 for gameplay slips: the original behind this setting); Steamwoven clears the
    /// price at a refused quote, so a refused item costs nothing.
    /// </summary>
    public bool ServiceKeepsStalePrice { get; init; }

    /// <summary>
    /// Ledger R6387-3 (0x573850, the tail 0x5746DB): a click in the item identify and repair windows ends by clearing the quote line whatever it did, the "no money" and refusal lines it has just written
    /// included, so the player never reads them, as the retail executable does. Steamwoven leaves the answer of a click that paid nothing on the line and remembers the clicked item, so resting on it does
    /// not replace the answer (doubtful behaviour, owner rule 2026-12-27: an answer is there to be read).
    /// </summary>
    public bool ServiceClickClearsLine { get; init; }

    /// <summary>
    /// Ledger R6387-4 (0x573850): the release of the click on the dialog reply that opened the identify or repair window is a click in that window, so an item that happens to lie under the pointer is paid
    /// for unseen, as the retail executable does. In Steamwoven that release only quotes the item (doubtful behaviour, owner rule 2026-12-27: nobody chose that item).
    /// </summary>
    public bool ServiceReplyReleasePays { get; init; }

    /// <summary>
    /// Ledger R5774-2: gold or ammunition that falls on a stack of its kind in a junk pile is added to it, and the stack keeps its own decay event (0x466640 touches none), so
    /// coins dropped now vanish with the old stack, perhaps in a minute, as the retail executable does. Steamwoven gives the grown stack the later of the two times (doubtful
    /// behaviour, owner rule 2026-12-27: a drop lies two days, whatever it falls on); a stack that does not decay stays so.
    /// </summary>
    public bool MergedStackKeepsOldDecay { get; init; }

    /// <summary>
    /// Ledger R5773-2: gold or ammunition the hero gives to a junk pile in the loot window becomes a new object that no one schedules a decay for (0x464970 and 0x465A40 → 0x4617F0; only
    /// 0x461CA0 and the drop 0x466E50 call 0x468090), so it lies there for good while an ordinary item given beside it vanishes after two days, as the retail executable does. Steamwoven
    /// lets the stack decay as everything else in the pile (doubtful behaviour, owner rule 2026-12-27).
    /// </summary>
    public bool StackGivenToPileStays { get; init; }

    /// <summary>
    /// Ledger R5756-6 (0x578330): the barter quote joins its parts (the "not for sale" line, the price line and the markup in brackets) with nothing between them, and the installed lines have no space at
    /// their ends, so the text runs together, as the retail executable does. Steamwoven puts one space between them, as the original's own bet quote does (owner rule 2026-12-27, ARC-SCRIPT-5756).
    /// </summary>
    public bool QuotePartsRunTogether { get; init; }

    /// <summary>
    /// Ledger R6261-4 (0x574262 to 0x574430): a merchant's item or stack right-released in the barter window that the hero has no strength or room for stays where it is without a word, because the refusal's message is
    /// given the item's present owner (0x574334), and only the hero's is shown, as the retail executable does; the same item dragged over gives the reason. Steamwoven gives it for both
    /// (doubtful behaviour, owner rule 2026-12-27: the player should read why nothing moved).
    /// </summary>
    public bool RefusedRightReleaseBuyIsSilent { get; init; }

    /// <summary>
    /// Ledger R6490-2 (0x57431D, 0x574334): the same in the loot window. An item, coins or ammunition of a body, a container or a junk pile, right-released, that the hero has no strength or room for
    /// stays there without a word, while a drag gives the reason, as the retail executable does. Steamwoven gives it for both (doubtful behaviour, owner rule 2026-12-27).
    /// </summary>
    public bool RefusedRightReleaseTakeIsSilent { get; init; }

    /// <summary>
    /// Ledger R6503-1 (0x57431D, 0x574334): the same in the steal window. An item, coins or ammunition of the victim, right-released, that the hero has no strength or room for stays there without an attempt
    /// and without a word, as the retail executable does. Steamwoven gives the reason (doubtful behaviour, owner rule 2026-12-27).
    /// </summary>
    public bool RefusedRightReleaseStealIsSilent { get; init; }

    /// <summary>
    /// Ledger R6718-5 (0x57A320, 0x57CB10, 0x572370): the pick pocket cursor on a body opens its window at once, from as far as the hero sees it, without a step and without action points, and everything in it can
    /// be taken from there, as the retail executable does. In Steamwoven the hero walks up to the body, as after a click on it (doubtful behaviour, owner rule 2026-12-27: nobody empties a pack from ten tiles away).
    /// </summary>
    public bool PickPocketCursorOpensBodyFromAfar { get; init; }

    /// <summary>
    /// Ledger R6496-1 (0x579B60, 0x578AEA to 0x578B69, 0x578FAE): the bet is thrown at the release on the bet box, before the quantity question and the test of the coins, so a bet that is then cancelled,
    /// answered with 0 or refused has used up the saved roll and an armed fate point: Cancel escapes a loss, and wastes the fate point, as the retail executable does. Steamwoven keeps both until a bet is
    /// settled (doubtful behaviour, owner rule 2026-12-27: a bet that was never made decides nothing).
    /// </summary>
    public bool UnsettledBetUsesRoll { get; init; }

    /// <summary>
    /// Ledger R6545-1 (0x461F80, 0x579840, 0x578EA0): a merchant's coins may be staked on the bet box. Their price is always 0, so the limit and the coins test of the gate let them through whatever the hero's
    /// skill: a win takes the chosen coins for nothing and a loss costs nothing, as the retail executable does. In Steamwoven the merchant refuses them (doubtful behaviour, owner rule 2026-12-27: a bet
    /// needs something to lose).
    /// </summary>
    public bool MerchantCoinsAreAFreeBet { get; init; }

    /// <summary>
    /// Ledger R6249-3 (0x5788C0, 0x466640, 0x466AA0): an item moved to another cell of its holder's bag is taken out and inserted again, so a key ring that is moved while another ring is held gives its keys to the other one,
    /// as the retail executable does. In Steamwoven a ring that only changes its place keeps its keys (doubtful behaviour, owner rule 2026-12-27: tidying the bag is no exchange).
    /// </summary>
    public bool MovedKeyRingGivesItsKeys { get; init; }

    /// <summary>The original with every recorded fix; the default setting.</summary>
    public static readonly ItemRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour.</summary>
    public static readonly ItemRuleProfile Original = new() { Name = "original", RepairQuoteCountsDamageTwice = true, ContainerStackLookupFails = true,
        EncumbranceLagsOnStackMerge = true, StaleGoldHandleSharesStack = true, MovedKeyRingGivesItsKeys = true, WornMoveNeedsRoom = true, RestockDelayIsNarrow = true, ServiceKeepsStalePrice = true, ServiceClickClearsLine = true, ServiceReplyReleasePays = true, MergedStackKeepsOldDecay = true, StackGivenToPileStays = true, QuotePartsRunTogether = true, RefusedRightReleaseBuyIsSilent = true, RefusedRightReleaseTakeIsSilent = true, RefusedRightReleaseStealIsSilent = true, PickPocketCursorOpensBodyFromAfar = true, UnsettledBetUsesRoll = true, MerchantCoinsAreAFreeBet = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<ItemRuleProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static ItemRuleProfile? FromName(string? name) =>
        All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
