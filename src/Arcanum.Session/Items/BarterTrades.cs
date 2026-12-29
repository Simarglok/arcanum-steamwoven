namespace Arcanum.Session;

/// <summary>What the trades of the barter window ask the rest of the session: the moves of items, units and coins, and the records they fill.</summary>
internal interface IBarterPort
{
    /// <summary>The records of worn and deleted items as they are now.</summary>
    DurabilityDomain Durability { get; }
    /// <summary>The gold records, with the places kept for ones on their way.</summary>
    int GoldRecordCount { get; }
    /// <summary>A whole item of the NPC goes to the hero, off its slot when it is worn.</summary>
    InventoryMutationResult TakeItem(string npc, string item, SessionInsertCheck check, ISessionItemScriptHost? scripts, bool worn, SessionNpcWieldScripts? npcWearer);
    /// <summary>Units of an ammunition stack of the NPC go to the hero.</summary>
    InventoryMutationResult TakeUnits(string npc, string stack, int count, SessionItemKind newStackKind, SessionInsertCheck check, ISessionItemScriptHost? scripts);
    /// <summary>An item, or units of a stack, of the shown container goes to the hero.</summary>
    InventoryMutationResult TakeFromContainer(string container, string item, bool stack, int count, SessionItemKind newStackKind, SessionInsertCheck check, ISessionItemScriptHost? scripts);
    /// <summary>A whole item of the hero goes to the NPC or the container.</summary>
    InventoryMutationResult GiveItemTo(string holder, SessionHolderKind kind, string item, SessionInsertCheck check, bool identify, ISessionItemTriggers? triggers, ISessionItemScriptHost? scripts,
        NpcWearer? slotWearer, IReadOnlyList<int>? slotPoints, int? cell);
    /// <summary>Units of an ammunition stack of the hero go to the NPC or the container.</summary>
    InventoryMutationResult GiveUnitsTo(string holder, SessionHolderKind kind, string stack, int count, SessionItemKind newStackKind, SessionInsertCheck check, ISessionItemScriptHost? scripts);
    /// <summary>The hero's coins go to the NPC.</summary>
    InventoryMutationResult PayNpc(string npc, int coins, SessionItemKind pileKind, SessionInsertCheck check, ISessionItemScriptHost? scripts);
    /// <summary>The NPC's coins go to the hero for an item that already moved.</summary>
    InventoryMutationResult PayHero(string npc, int coins, ISessionItemScriptHost? scripts);
    /// <summary>Why the scripts of the NPC's pile or of the hero's new one could not be run at all, asked before the sold item moves; none when they can.</summary>
    GameSessionFailure PaymentScriptRefusal(ISessionItemScriptHost? scripts, string pile, string? emptied);
}

/// <summary>
/// The trades of the barter window between the hero and an NPC merchant, in the original's order (0x578EA0, ledger BT5): the item or the units move first, then the coins, only when the move succeeded. A lost bet
/// pays here too. It holds no state of its own. Contract: docs/world/barter-runtime.md.
/// </summary>
internal sealed class BarterTrades(SessionCore core, HeroDomain? hero, InventoryDomain inventory, HolderStocks stocks, GameSessionLimits limits, IBarterPort session)
{
    private readonly SessionCore _core = core;
    private readonly HeroDomain? _hero = hero;
    private readonly InventoryDomain _inventory = inventory;
    private readonly HolderStocks _stocks = stocks;
    private readonly GameSessionLimits _limits = limits;
    private readonly IBarterPort _session = session;

    /// <summary>
    /// The hero buys <paramref name="count"/> of an NPC's item for <paramref name="unitPrice"/> each: a whole item (count 1) through
    /// <see cref="GameSessionOwner.TakeItemFromNpc"/>, or units of an ammunition stack through <see cref="GameSessionOwner.TakeAmmoFromNpc"/> (a new hero stack of
    /// <paramref name="newStackKind"/>); then the hero pays <c>count × unitPrice</c> to the NPC through <see cref="GameSessionOwner.GiveGoldToNpc"/> (a new
    /// pile of <paramref name="pileKind"/> after <paramref name="npcInsert"/>). Refused before any effect, beyond those calls' refusals: a
    /// negative price or a count below 1 or above 1 for an item (<see cref="GameSessionFailure.InvalidItem"/>), a total past 32 bits
    /// (<see cref="GameSessionFailure.BudgetExceeded"/>), a hero with fewer coins than the total (<see cref="GameSessionFailure.GoldShort"/>,
    /// the original's "not enough money": its unit test before the move, its rolled-back stack payment after), and the payment's own
    /// refusals that do not depend on the move (an NPC pile past 32 bits, a full pile budget, and for an NPC without a pile a transfer
    /// script or a full NPC item budget or list, checked before the move). A payment refused after the move (the host's insert check for a
    /// new pile, an exhausted made number, coins an insert-item script spent) leaves the item with the hero and reports the payment's
    /// failure with <see cref="InventoryMutationResult.Item"/> set, as the original leaves a moved item that its payment failed.
    /// ARC-WORLD-090: with a <paramref name="container"/> (the merchant's substitute container on the actor's map, not spilled) the item
    /// comes out of the container's current list (a seed item or one a sale put there: <see cref="GameSessionOwner.TakeItemFromNpc"/>'s rules with the
    /// container as holder, or units of one of its stacks); the coins still go to the NPC (0x578EA0 pays the NPC object, never the
    /// container); a container its seed does not list is <see cref="GameSessionFailure.UnknownHolder"/>.
    /// ARC-UI-1926: with <paramref name="wornItem"/> the item is one the NPC wears (the barter window's doll view): the move takes it off its slot as a loot does
    /// (<see cref="GameSessionOwner.TakeItemFromNpc"/> with <c>unwield</c>, over <paramref name="npcWearer"/>), no container.
    /// </summary>
    internal InventoryMutationResult BarterBuy(GameSessionVersion expected, string npc, string item, int count, int unitPrice, SessionItemKind newStackKind,
        SessionItemKind pileKind, SessionInsertCheck heroInsert, SessionInsertCheck npcInsert, ISessionItemScriptHost? scripts = null, string? container = null,
        bool wornItem = false, SessionNpcWieldScripts? npcWearer = null)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(heroInsert);
        ArgumentNullException.ThrowIfNull(npcInsert);
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !SessionValidation.Entity(item) ||
            unitPrice < 0 || count < 1 || pileKind.Type != SessionItemType.Gold || !ValidContainer(container, npc) ||
            (wornItem && container is not null)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!_core.IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!_stocks.KnownNpc(npc)) return RejectItem(GameSessionFailure.UnknownHolder);
        if (container is not null && !_stocks.ShownContainer(container)) return RejectItem(GameSessionFailure.UnknownHolder);
        var stack = (container is null ? _stocks.NpcStacks(npc) : _stocks.ContainerStacks(container)).Any(pair => pair.Stack.Entity == item);
        if (!stack && count != 1) return RejectItem(GameSessionFailure.InvalidItem);
        var total = (long)unitPrice * count;
        if (total > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (total > 0)
        {
            if (_hero is null) return RejectItem(GameSessionFailure.GoldUnavailable);
            if (_inventory.Gold < total) return RejectItem(GameSessionFailure.GoldShort);
            if (_stocks.NpcPile(npc) is { } pile)
            {
                if (pile.Quantity + total > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
                if (!_inventory.Piles.ContainsKey(pile.Entity) && _session.GoldRecordCount >= _limits.MaxGoldRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
            }
            else
            {
                if (_session.GoldRecordCount >= _limits.MaxGoldRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
                if (_inventory.AddedTo(npc).Count + _stocks.SeedItemCount(npc) >= SessionMapInventorySeed.MaxListLength || _inventory.NpcHeld >= _limits.MaxNpcItems)
                    return RejectItem(GameSessionFailure.BudgetExceeded);
            }
        }
        var moved = container is not null ? _session.TakeFromContainer(container, item, stack, count, newStackKind, heroInsert, scripts)
            : stack ? _session.TakeUnits(npc, item, count, newStackKind, heroInsert, scripts)
                : _session.TakeItem(npc, item, heroInsert, scripts, wornItem, npcWearer);
        // A recipient's transfer script that declined the item (DeclinedBy, ARC-SCRIPT-2827) leaves it with the hero: no payment.
        // ARC-SCRIPT-3232: a new stack refused by the hero's get script or insert check and left on the tile is a success of the move (0x4658E0 reports it), so it is paid for.
        if (moved.Disposition != GameSessionDisposition.Changed || moved.DeclinedBy is not null && !moved.OnTile || total == 0) return moved;
        var paid = _session.PayNpc(npc, (int)total, pileKind, npcInsert, scripts);
        return paid.Disposition == GameSessionDisposition.Changed ? moved with { Version = _core.Version, Scripts = [.. moved.Scripts, .. paid.Scripts], Messages = [.. moved.Messages, .. paid.Messages] }
            : paid with { Item = moved.Item, ItemSpells = moved.ItemSpells, Version = _core.Version };
    }

    /// <summary>
    /// ARC-UI-2215 (a lost bet, flags 0x11 of 0x579B60 → 0x578EA0, ledger GB3, GB6): the hero pays <c>count × unitPrice</c> to the NPC for a staked item
    /// and the item stays where it is. The move block of 0x578EA0 is skipped under bit 0x10; the payment through 0x464830 (<see cref="GameSessionOwner.GiveGoldToNpc"/>)
    /// still runs. <see cref="BarterBuy"/>'s input checks apply, plus a stake the holder (the NPC, or the shown container) really lists
    /// (<see cref="GameSessionFailure.ItemNotAvailable"/>) and, for an ammunition stack, units enough (<see cref="GameSessionFailure.AmmoShort"/>), or for the NPC's own coins, coins enough (<see cref="GameSessionFailure.GoldShort"/>); no room test for the hero, no item scripts. A total of 0 pays nothing and still counts
    /// as one change (the caller's roll, draws and fate stand in this revision); a payment's refusals leave everything as it was.
    /// </summary>
    internal InventoryMutationResult PayForStakedItem(string npc, string item, int count, int unitPrice, SessionItemKind pileKind, SessionInsertCheck npcInsert, string? container)
    {
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !SessionValidation.Entity(item) ||
            unitPrice < 0 || count < 1 || pileKind.Type != SessionItemType.Gold || !ValidContainer(container, npc)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!_stocks.KnownNpc(npc)) return RejectItem(GameSessionFailure.UnknownHolder);
        if (container is not null && !_stocks.ShownContainer(container)) return RejectItem(GameSessionFailure.UnknownHolder);
        var source = (container is null ? _stocks.NpcStacks(npc) : _stocks.ContainerStacks(container)).Select(pair => pair.Stack).Cast<SessionAmmoRecord?>().FirstOrDefault(pair => pair!.Value.Entity == item);
        var coins = container is null ? _stocks.HolderPiles(npc, SessionHolderKind.Npc, ownList: true).Where(pile => pile.Entity == item).Select(pile => (int?)pile.Quantity).FirstOrDefault() : null;
        if (SessionGambleBet.UnitsRefusal(source?.Units, coins, count) is { } refused) return RejectItem(refused);
        if (source is null && coins is null && _stocks.QueryHolderItems(container ?? npc)?.Any(listed => listed.Entity == item) != true) return RejectItem(GameSessionFailure.ItemNotAvailable);
        var total = (long)unitPrice * count;
        if (total > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (total > 0) return _session.PayNpc(npc, (int)total, pileKind, npcInsert, null);
        if (_core.Revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        _core.Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, _core.Version);
    }

    /// <summary>
    /// The hero sells <paramref name="count"/> of its item to an NPC for <paramref name="unitPrice"/> each (the caller's quote, already
    /// limited to the NPC's coins, 0x575360): a whole item (count 1) through <see cref="GameSessionOwner.GiveItemToNpc"/>, or units of an ammunition stack
    /// through <see cref="GameSessionOwner.GiveAmmoToNpc"/> (a new NPC stack of <paramref name="newStackKind"/>); then the NPC pays <c>count × unitPrice</c>
    /// through <see cref="GameSessionOwner.TakeGoldFromNpc"/>. Refused before any effect, beyond those calls' refusals: <see cref="BarterBuy"/>'s input
    /// checks, an NPC with fewer coins than the total (<see cref="GameSessionFailure.GoldShort"/>, the original's rolled-back stack sale),
    /// a payment pile whose scripts cannot be run at all (no <paramref name="scripts"/> host, a row the host does not read; ARC-SCRIPT-2855, <see cref="GameSessionFailure.ItemScriptUnsupported"/>), a hero sum past 32 bits or a full record
    /// budget (<see cref="GameSessionFailure.BudgetExceeded"/>). ARC-WORLD-090: with a <paramref name="container"/> the item goes into the
    /// container's list (0x578EA0 moves a sold item into the shown object: <see cref="GameSessionOwner.GiveItemToNpc"/>'s rules with the container as
    /// holder; units of ammunition join its first stack of the prototype, R5773-2); the coins still come
    /// from the NPC. ARC-SCRIPT-4649 (IAD4): a payment script run that fails after the item moved does not stop the payment: the coins are paid and the changed result names the failure. With <paramref name="identify"/> (a merchant that is not a follower, BT5) a whole item that moved is marked identified
    /// in the move's revision; a full identified budget refuses before any effect. ARC-MAGIC-1743: with <paramref name="scripts"/> a sold item with item event scripts runs them as the move does
    /// (<see cref="GameSessionOwner.GiveItemToNpc"/>); without a host it is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>). A whole item lies on the released <paramref name="cell"/> when it is free there, else on the first free place (R6522-1); units of ammunition know none.
    /// </summary>
    internal InventoryMutationResult BarterSell(GameSessionVersion expected, string npc, string item, int count, int unitPrice, SessionItemKind newStackKind,
        SessionInsertCheck npcInsert, string? container = null, bool identify = false, ISessionItemScriptHost? scripts = null, int? cell = null) =>
        SellCore(expected, npc, item, count, unitPrice, newStackKind, npcInsert, container, identify, scripts, null, null, cell: cell);

    // BarterSell's body; ARC-UI-2159: slotWearer (with the item's listed points) is the merchant as the wearer of a sale onto a slot of its doll.
    internal InventoryMutationResult SellCore(GameSessionVersion expected, string npc, string item, int count, int unitPrice, SessionItemKind newStackKind,
        SessionInsertCheck npcInsert, string? container, bool identify, ISessionItemScriptHost? scripts, NpcWearer? slotWearer, IReadOnlyList<int>? slotPoints, ISessionItemTriggers? triggers = null, int? cell = null)
    {
        _core.ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(npcInsert);
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !SessionValidation.Entity(item) ||
            unitPrice < 0 || count < 1 || !ValidContainer(container, npc)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!_core.IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!_stocks.KnownNpc(npc)) return RejectItem(GameSessionFailure.UnknownHolder);
        if (container is not null && !_stocks.ShownContainer(container)) return RejectItem(GameSessionFailure.UnknownHolder);
        var stack = _inventory.Hero.PackKinds.Any(held => held.Entity == item && held.Kind.Type == SessionItemType.Ammo);
        if (!stack && count != 1) return RejectItem(GameSessionFailure.InvalidItem);
        var total = (long)unitPrice * count;
        if (total > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (total > 0)
        {
            if (_hero is null) return RejectItem(GameSessionFailure.GoldUnavailable);
            if (_stocks.NpcPile(npc) is not { } pile || pile.Quantity < total) return RejectItem(GameSessionFailure.GoldShort);
            // ARC-SCRIPT-2855, ARC-SCRIPT-4649: what keeps the payment's scripts from running at all (no host, a row the host does not read) refuses the sale here, with nothing moved. A run that is made and then fails is found only after the item moved, and the coins are paid then.
            if (_session.PaymentScriptRefusal(scripts, pile.Entity, pile.Quantity == total ? npc : null) is not GameSessionFailure.None and var unpaid) return RejectItem(unpaid);
            if (_inventory.Gold + total > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
            if (pile.Quantity == total ? !_session.Durability.Records.ContainsKey(pile.Entity) && _session.Durability.Count >= _limits.MaxDurabilityRecords
                : !_inventory.Piles.ContainsKey(pile.Entity) && _session.GoldRecordCount >= _limits.MaxGoldRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        }
        var into = container ?? npc;
        var kind = container is null ? SessionHolderKind.Npc : SessionHolderKind.Container;
        var moved = stack ? _session.GiveUnitsTo(into, kind, item, count, newStackKind, npcInsert, scripts) : _session.GiveItemTo(into, kind, item, npcInsert, identify, triggers, scripts, slotWearer, slotPoints, cell);
        // ARC-SCRIPT-2827: the merchant's transfer script declined the item (DeclinedBy): it stays with the hero and nothing is paid. ARC-SCRIPT-2911: a new stack whose get script skipped the default (DeclinedBy = Get, Changed) lies on the
        // ground and the original's call reports success, so the units are paid for.
        if (moved.Disposition != GameSessionDisposition.Changed || moved.DeclinedBy is { } declined && declined != SessionScriptPoint.Get || total == 0) return moved;
        var paid = _session.PayHero(npc, (int)total, scripts);
        return paid.Disposition == GameSessionDisposition.Changed
            ? moved with { Failure = moved.Failure != GameSessionFailure.None ? moved.Failure : paid.Failure, Version = _core.Version, InsertScript = paid.InsertScript ?? moved.InsertScript, Scripts = [.. moved.Scripts, .. paid.Scripts], Messages = [.. moved.Messages, .. paid.Messages] }
            : paid with { Item = moved.Item, ItemSpells = moved.ItemSpells, Version = _core.Version, Scripts = moved.Scripts, InsertScript = moved.InsertScript, Messages = moved.Messages };
    }

    private static bool ValidContainer(string? container, string npc) => container is null ||
        SessionValidation.Entity(container) && !container.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) && container != npc;

    private InventoryMutationResult RejectItem(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, null, _core.Version);
}
