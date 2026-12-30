using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// The moves of the loot window between the hero and what it shows (0x5788C0 → 0x578EA0, ledger QW5, R5773): a body, a container, or a junk pile the session made. Coins and
/// ammunition go by the count (0x464830, 0x4658E0), everything else whole (0x461CA0). The session holds the rules; this names the call for each kind of holder.
/// </summary>
public static class AreaLootMoves
{
    /// <summary>
    /// The hero's item, worn or not, goes into the shown holder. <paramref name="kitMove"/> are the move facts of the hero's kit. The holder's transfer script, the no-drop flag and then the insert check
    /// answer in this order (0x461CA0); a refusal leaves the item where it was and the player reads its line of <c>mes\item.mes</c> (0x4673F0).
    /// The item lies on the released <paramref name="cell"/> of the holder's grid when it fits there (0x466390, ledger R6489-1), else, and without a cell (a right release), on the first free place.
    /// </summary>
    public static InventoryMutationResult Give(GameSessionOwner session, AreaInventoryHost host, string holder, string item, IReadOnlyList<SessionGridMoveItem?>? kitMove, ISessionItemTriggers? triggers, int? cell = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var scripts = host.ItemScripts(session);
        if (SessionJunkPile.Number(holder) is not null)
        {
            if (host.GridMoveItem(session, item, kitMove) is not { } facts) return new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidItem, null, null, session.Version);
            var laid = session.DropHeroItem(session.Version, item, facts, scripts, triggers, holder, cell);
            return session.NoteHeroTransferRefusal(laid.Failure == GameSessionFailure.ItemNotDroppable ? laid with { PcMessage = GameSessionOwner.NoDropMessage } : laid);
        }
        var check = HolderCheck(session, host, holder);
        var given = session.GiveItemToNpc(session.Version, holder, item, check, triggers, scripts, cell);
        if (given.Failure == GameSessionFailure.UnknownHolder) given = session.GiveItemToContainer(session.Version, holder, item, check, triggers, scripts, cell);
        return session.NoteHeroTransferRefusal(given);
    }

    /// <summary>
    /// The hero's item is released on a slot of the body's doll (0x574B76 to 0x574EAE, ledger R6489-3): the wear test with the body as the wearer (<see cref="AreaHolderWear"/>) and a filled slot put it back
    /// without a word (<see cref="PutBack"/>); on an empty slot it takes the path of the drag, where the weight still refuses with its line and the room is not asked, and the body wears it.
    /// </summary>
    /// <param name="wearable">The item's wear facts; null for coins, ammunition and what has none, which no slot takes.</param>
    public static InventoryMutationResult GiveOnSlot(GameSessionOwner session, AreaInventoryHost host, string body, string item, EquipmentSlot slot, SessionWearableItem? wearable, ISessionItemTriggers? triggers)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        InventoryMutationResult back = new(GameSessionDisposition.Rejected, GameSessionFailure.InvalidEquipment, null, null, session.Version);
        if (wearable is null || !AreaHolderWear.Takes(session, host, body, wearable, slot)) return back;
        // A sale for nothing is this move: the item goes into the body's list and its worn record names it, in one revision.
        return session.NoteHeroTransferRefusal(session.BarterSellWorn(session.Version, body, item, slot, wearable, 0, wearable.Kind, host.NpcSlotInsertCheck?.Invoke(body) ?? AreaInventoryHost.DiagnosticInsertCheck,
            scripts: host.ItemScripts(session), npcWearer: host.NpcWearer?.Invoke(AreaHolderWear.MapOf(session, body), body), triggers: triggers));
    }

    /// <summary>Whether <see cref="GiveOnSlot"/> put the item back: the slot does not take it, and the player reads nothing.</summary>
    public static bool PutBack(InventoryMutationResult result) => result is { Disposition: GameSessionDisposition.Rejected, Failure: GameSessionFailure.InvalidEquipment };

    /// <summary>How many coins or units the hero's stack holds: what a give may ask about.</summary>
    public static int HeroUnits(GameSessionOwner session, string stack, SessionItemKind kind)
    {
        ArgumentNullException.ThrowIfNull(session);
        return kind.Type == SessionItemType.Gold ? session.QueryGold() : session.QueryAmmo(stack)?.Units ?? 0;
    }

    /// <summary>
    /// The question of a right release before anything is lifted (0x574262 to 0x574430, R5773-4): the holder's insert check with the whole stack. The refusal, which the player reads, or null when the
    /// move may go on; no script has run and the no-drop flag was not asked.
    /// </summary>
    public static InventoryMutationResult? RefusedBeforeLift(GameSessionOwner session, AreaInventoryHost host, string holder, string item, SessionItemKind kind)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var verdict = InsertVerdict(session, host, holder, item, kind);
        return verdict == SessionInsertVerdict.Accepted ? null
            : session.NoteHeroTransferRefusal(new(GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, null, verdict, session.Version));
    }

    /// <summary>The holder's answer to the hero's thing, a pile whole, before anything moves; untold.</summary>
    internal static SessionInsertVerdict InsertVerdict(GameSessionOwner session, AreaInventoryHost host, string holder, string item, SessionItemKind kind) =>
        HolderCheck(session, host, holder)(new(item, new(kind, 0, 0, -1, null, [])));

    // The insert check of the shown holder (0x466510): the weight and the room of a body, dead or alive, the room alone of a container or a junk pile. A body the host has no combat values of answers its room.
    // A key for a critter that holds a key ring needs neither (0x4631A0).
    internal static SessionInsertCheck HolderCheck(GameSessionOwner session, AreaInventoryHost host, string holder)
    {
        if (host.NpcGridInsertCheck?.Invoke(holder) is not { } critter)
            return item => session.QueryHolderRoom(holder, item) ? SessionInsertVerdict.Accepted : SessionInsertVerdict.NoRoom;
        return item => item.Facts.Kind.Type == SessionItemType.Key && (session.QueryHolderItems(holder) ?? []).Any(held => held.Facts.Kind.Type == SessionItemType.KeyRing)
            ? SessionInsertVerdict.Accepted : critter(item);
    }

    /// <summary>
    /// So many of the hero's coins (<see cref="SessionHeroGrid.GoldEntity"/>) or units of one of its ammunition stacks go into the shown holder. A stack that is there grows without a test; a new
    /// one needs the weight and the room of a body, the room of a container, and lies on the holder's tile without them.
    /// </summary>
    public static InventoryMutationResult GiveStack(GameSessionOwner session, AreaInventoryHost host, string holder, string stack, SessionItemKind kind, int count)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var scripts = host.ItemScripts(session);
        var gold = kind.Type == SessionItemType.Gold;
        if (SessionJunkPile.Number(holder) is not null)
            return gold ? session.DropHeroGold(session.Version, count, kind, scripts, holder) : session.DropHeroAmmo(session.Version, stack, count, kind, scripts, holder);
        var check = HolderCheck(session, host, holder);
        return gold ? session.GiveGoldToNpc(session.Version, holder, count, kind, check, scripts) : session.GiveAmmoToNpc(session.Version, holder, stack, count, kind, check, scripts);
    }

    /// <summary>
    /// An item of the shown holder goes to the hero (a drag onto the grid or the doll, the Take button). A refusal leaves it with the holder and the player reads its line of <c>mes\item.mes</c> once
    /// (0x461CA0 → 0x4673F0, ledger R6490-1); a script's refusal has none.
    /// </summary>
    public static InventoryMutationResult Take(GameSessionOwner session, AreaInventoryHost host, string holder, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        return RefusalNoted(session, host.Loot(session, holder, item));
    }

    /// <summary>
    /// The holder's item is released on a slot of the hero's doll (0x574BF7, ledger R6490-3): the wear test comes before anything moves, and its refusal, which the player reads, leaves the item with the
    /// holder. Coins, ammunition and whatever else has no slot are refused here too, with line 103. Null: the item's facts do not read, and nothing is told.
    /// </summary>
    public static EquipmentRefusal? RefusedOnHeroSlot(GameSessionOwner session, AreaInventoryHost host, string item, SessionItemKind kind, EquipmentSlot slot, SessionWearArtCheck art)
    {
        ArgumentNullException.ThrowIfNull(host);
        return host.HolderItemWearTested(session, item, kind) is { } tested ? AreaHeroWear.Refusal(session, tested, slot, art) : null;
    }

    /// <summary>
    /// The question of a right release on the holder's item before anything is lifted (0x57431D, R6490-2): the hero's insert check with the whole stack. The refusal, or null when the move may go on.
    /// The original tells it to the item's owner, so the player reads nothing (<see cref="Arcanum.Simulation.Items.ItemRuleProfile.RefusedRightReleaseTakeIsSilent"/>).
    /// </summary>
    public static InventoryMutationResult? TakeRefusedBeforeLift(GameSessionOwner session, AreaInventoryHost host, string holder, string item) =>
        TakeRefused(session, host, holder, item) is not { } refused ? null : session.Rules.Items.RefusedRightReleaseTakeIsSilent ? refused : session.NoteHeroTransferRefusal(refused);

    /// <summary>
    /// One line of Take all (0x579770, R6490-5): the hero's insert check comes first and its refusal is silent in both rule modes, so an item, coins or ammunition without weight or room stay with the holder;
    /// an item with the no-drop flag that passes it is refused with its line.
    /// </summary>
    [OriginalFunction(0x579770, OriginalFunctionScope.Partial)]
    public static InventoryMutationResult TakeOfAll(GameSessionOwner session, AreaInventoryHost host, string holder, AreaInventoryLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return TakeRefused(session, host, holder, line.Entity) ?? (line.StackKind is { Type: SessionItemType.Gold } gold ? TakeStack(session, host, holder, line.Entity, gold, line.Units) : Take(session, host, holder, line.Entity));
    }

    /// <summary>The hero's insert check on the holder's item with the whole stack: the refusal, untold, or null.</summary>
    internal static InventoryMutationResult? TakeRefused(GameSessionOwner session, AreaInventoryHost host, string holder, string item)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var items = SessionJunkPile.Number(holder) is null ? session.QueryHolderItems(holder)
            : session.QueryMapInventory(session.QueryActor().Map)?.JunkPiles.FirstOrDefault(pile => pile.Entity == holder)?.Items;
        // An item the holder does not list is the move's to refuse.
        if (items?.FirstOrDefault(held => held.Entity == item) is not { } listed) return null;
        var verdict = session.QueryHeroInsertVerdict(listed, host.InsertCheck);
        return verdict == SessionInsertVerdict.Accepted ? null : new(GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, null, verdict, session.Version);
    }

    // A stack that lies on the hero's tile for lack of weight or room was moved, and the session noted its line.
    private static InventoryMutationResult RefusalNoted(GameSessionOwner session, InventoryMutationResult result) =>
        result.Disposition == GameSessionDisposition.Rejected ? session.NoteHeroTransferRefusal(result) : result;

    /// <summary>So many coins or units of a stack of the shown holder go to the hero.</summary>
    public static InventoryMutationResult TakeStack(GameSessionOwner session, AreaInventoryHost host, string holder, string stack, SessionItemKind kind, int count)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        var scripts = host.ItemScripts(session);
        var pile = SessionJunkPile.Number(holder) is not null;
        if (kind.Type == SessionItemType.Gold)
            return RefusalNoted(session, pile ? session.TakeGoldFromJunkPile(session.Version, holder, stack, count, scripts) : session.TakeGoldFromNpc(session.Version, holder, count, stack, scripts));
        return RefusalNoted(session, pile ? session.TakeAmmoFromJunkPile(session.Version, holder, stack, count, kind, host.InsertCheck, scripts)
            : session.TakeAmmoFromNpc(session.Version, holder, stack, count, kind, host.InsertCheck, scripts));
    }

    /// <summary>What the window says after <see cref="Give"/>, <see cref="GiveOnSlot"/> or <see cref="RefusedBeforeLift"/>.</summary>
    public static string GivenText(InventoryMutationResult result, string name) => AreaInventoryHost.Moved(result) ? $"put {name} into the holder{AreaInventoryHost.Printed(result)}"
        : PutBack(result) ? $"{name} went back to its place" : "not moved: " + (result.Failure == GameSessionFailure.InsertRefused ? result.Verdict == SessionInsertVerdict.TooHeavy ? "the holder cannot carry that much weight" : "the holder has no free room"
            : AreaInventoryHost.NotMoved(result));

    /// <summary>What the window says after <see cref="GiveStack"/>.</summary>
    public static string GivenText(InventoryMutationResult result, string name, int count) => result.Disposition switch
    {
        GameSessionDisposition.Changed => $"put {count} of {name} into the holder{AreaInventoryHost.OnTileNote(result, recipientHero: false)}{AreaInventoryHost.Printed(result)}",
        GameSessionDisposition.NoChange => $"put nothing: 0 of {name}",
        _ => $"not moved: {AreaInventoryHost.Refusal(result.Failure, result.Verdict)}",
    };

    /// <summary>What the window says after <see cref="Take"/> or <see cref="TakeRefusedBeforeLift"/>.</summary>
    public static string TakenText(InventoryMutationResult result, string name) =>
        AreaInventoryHost.Moved(result) ? $"took {name}{AreaInventoryHost.Printed(result)}" : $"not taken: {AreaInventoryHost.NotMoved(result)}";

    /// <summary>What the window says after <see cref="TakeStack"/>.</summary>
    public static string TakenText(InventoryMutationResult result, string name, int count) => result.Disposition switch
    {
        GameSessionDisposition.Changed => $"took {count} of {name}{AreaInventoryHost.OnTileNote(result)}{AreaInventoryHost.Printed(result)}",
        GameSessionDisposition.NoChange => $"took nothing: 0 of {name}",
        _ => $"not taken: {AreaInventoryHost.Refusal(result.Failure, result.Verdict)}",
    };
}
