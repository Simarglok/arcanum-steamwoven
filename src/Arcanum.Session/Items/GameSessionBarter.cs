using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation;
using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>ARC-WORLD-090: what a barter window's open changed: the coins and piles that moved from the substitute container onto the
/// merchant, the merchant's pile they joined (null when none moved) and how many items it newly marked identified.</summary>
public readonly record struct SessionBarterOpenResult(GameSessionDisposition Disposition, GameSessionFailure Failure, int Coins, int Piles,
    string? Pile, int Identified, GameSessionVersion Version)
{
    /// <summary>ARC-SCRIPT-2855: the lines the moved piles' insert-item scripts printed, in order, for the host to show; empty when none ran.</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get => _messages ?? Array.Empty<SessionScriptMessage>(); init => _messages = value; }
    private readonly IReadOnlyList<SessionScriptMessage>? _messages;
}

/// <summary>
/// ARC-UI-050: the barter window's trades between the hero and an NPC merchant, in the original's order (0x578EA0, ledger BT5): the item
/// (or ammunition units) moves first, then the coins, only when the move succeeded. The price is the caller's (the barter rules of
/// <see cref="Arcanum.Simulation.Items.TradeRules"/>); a price of 0 moves the item for nothing, as a follower's window does. The reaction
/// change of a generous trade is the caller's next command. ARC-WORLD-090: a merchant's substitute container (NPC field 0x126, which the
/// host finds) is the shown side: <see cref="OpenBarter"/> moves its coins onto the merchant and identifies both lists, and the trades
/// move items out of and into it while the coins stay the merchant's. Contract: docs/world/barter-runtime.md.
/// </summary>
public sealed partial class GameSessionOwner : IBarterPort, IGamblePort
{
    /// <summary>
    /// The hero's haggle as the barter price reads it (0x461F80 through 0x4C62E0 and 0x4C60C0): its effectiveness (4L + 10, +10 for
    /// extraordinary intelligence, the game difficulty, the 95 cap, <see cref="SkillCheckRules.Effectiveness"/>) and its training; null
    /// without a hero or its life record.
    /// </summary>
    public (int Effectiveness, Arcanum.Simulation.Combat.SkillTraining Training)? QueryHeroHaggle()
    {
        ThrowIfDisposed();
        if (_hero is null || _life.Hero is null) return null;
        var request = HeroSkillRequest(Skill.Haggle, null);
        return (SkillCheckRules.Effectiveness(Skill.Haggle, request.Level, request.Effectiveness), request.Training);
    }

    /// <summary>
    /// ARC-WORLD-090: the open of a barter window with the NPC on the actor's map (0x572640 in barter mode, ledger BT4, BT11): with a
    /// substitute <paramref name="container"/> (the host's: NPC field 0x126 of an NPC without a leader, within 20 tiles, 0x45F650), every
    /// gold pile in the container's list moves onto the NPC in list order (0x464830 with the pile given: the container's pile is
    /// destroyed, the NPC's first pile grows, an NPC without one gets a new <c>made:n</c> pile of <paramref name="pileKind"/> after
    /// <paramref name="npcInsert"/>, which sees the first pile's coins); then, when <paramref name="identify"/> (the host's: no PC at the top
    /// of the NPC's leader chain, 0x45DDA0), every item of the NPC's list and of the container's is marked identified (0x4643D0: item flag
    /// 0x1 on each list entry, worn and gold included). A pile of 0 coins stays in the container: the original's loop finds it again for
    /// ever (BT11, a hang: a technical bug, fixed in both modes without a switch). Refused before any effect: an invalid input
    /// (<see cref="GameSessionFailure.InvalidItem"/>), the version, no seed for the actor's map (<see cref="GameSessionFailure.InventoryUnavailable"/>),
    /// an NPC no attached seed lists (a companion carried here is listed by its home map's seed) or a container (not spilled) the actor's map seed does not list (<see cref="GameSessionFailure.UnknownHolder"/>), a pile with an
    /// insert-item script when there is no <paramref name="scripts"/> host (ARC-SCRIPT-2855, ledger NT1: with one the event runs on each moved pile first, 0x464830 → 0x441980 point 21 with the merchant as the triggerer, applied with the move (all runs before the first pile moves; the original's 0x4643D0 loop moves pile by pile, so a later pile's script reads the state before the earlier piles joined the merchant's: a limit), a run
    /// the session cannot apply refuses: <see cref="GameSessionFailure.ItemScriptUnsupported"/>), a sum past 32 bits or a full record, list or identified
    /// budget (<see cref="GameSessionFailure.BudgetExceeded"/>), the revision, and the new pile's refusals of <see cref="GiveGoldToNpc"/>.
    /// One revision; nothing to move or mark is no change.
    /// </summary>
    [Arcanum.Simulation.OriginalFunction(0x572640, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    [OriginalFunction(0x4643D0, OriginalFunctionScope.Partial)]
    public SessionBarterOpenResult OpenBarter(GameSessionVersion expected, string npc, string? container, bool identify, SessionItemKind pileKind,
        SessionInsertCheck npcInsert, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(npcInsert);
        SessionBarterOpenResult Refuse(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, 0, 0, null, 0, Version);
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || pileKind.Type != SessionItemType.Gold ||
            container is not null && (!SessionValidation.Entity(container) || container.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || container == npc))
            return Refuse(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return Refuse(GameSessionFailure.StaleVersion);
        var map = _actor.Map;
        if (!_inventory.Seeds.TryGetValue(map, out var seed)) return Refuse(GameSessionFailure.InventoryUnavailable);
        // ARC-WORLD-3118: a companion carried to this map is listed by its home map's seed (the actor's map first, else another attached one, NI4: an object stands on one map).
        if (!NpcHolderSeed(npc, out var merchantMap, out var merchantSeed, out var merchant)) return Refuse(GameSessionFailure.UnknownHolder);
        SessionSeedHolder? box = null;
        if (container is not null && (!seed.Holders.TryGetValue(container, out box) || box.Kind != SessionHolderKind.Container || SpillCell(map, seed, container) is not null))
            return Refuse(GameSessionFailure.UnknownHolder);
        var stock = box is null ? [] : _inventory.Current(seed, box, entry => DroppedCell(map, seed, entry)).ToArray();
        var piles = stock.Where(entry => entry.Facts.Kind.Type == SessionItemType.Gold && (entry.Facts.Quantity ?? 0) != 0).ToArray();
        var coins = piles.Sum(entry => (long)entry.Facts.Quantity!.Value);
        var target = piles.Length == 0 ? null : NpcPile(npc);
        if (target is { } grown && grown.Quantity + coins > int.MaxValue || target is null && coins > int.MaxValue) return Refuse(GameSessionFailure.BudgetExceeded);
        // The pile records after the move: the moved piles' go, the merchant's pile gets one unless it has one.
        var records = GoldRecordCount - piles.Count(entry => _inventory.Piles.ContainsKey(entry.Entity)) +
            (piles.Length > 0 && (target is null || !_inventory.Piles.ContainsKey(target.Value.Entity)) ? 1 : 0);
        if (records > _limits.MaxGoldRecords) return Refuse(GameSessionFailure.BudgetExceeded);
        if (_durability.Count + piles.Count(entry => !_durability.Records.ContainsKey(entry.Entity)) > _limits.MaxDurabilityRecords) return Refuse(GameSessionFailure.BudgetExceeded);
        var moved = piles.Select(entry => entry.Entity).ToHashSet(StringComparer.Ordinal);
        var marked = !identify ? [] : _inventory.Current(merchantSeed, merchant, entry => DroppedCell(merchantMap, merchantSeed, entry)).Select(entry => entry.Entity)
            .Concat(stock.Select(entry => entry.Entity).Where(entity => !moved.Contains(entity)))
            .Where(entity => !_inventory.Identified.Contains(entity)).Distinct(StringComparer.Ordinal).ToList();
        var sourceFirst = piles.Length > 0 && SourceFirst(scripts, npc, hero: false);
        // A new pile of the merchant's is identified too.
        if (_inventory.Identified.Count + marked.Count + (identify && piles.Length > 0 && target is null ? (sourceFirst ? piles.Length : 1) : 0) > SessionInventoryState.MaxIdentified)
            return Refuse(GameSessionFailure.BudgetExceeded);
        if (piles.Length == 0 && marked.Count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, 0, 0, null, 0, Version);
        if (_revision == long.MaxValue) return Refuse(GameSessionFailure.RevisionExhausted);
        // ARC-SCRIPT-2855 (BT11, NT1): each moved pile's insert-item script (21) runs first with the merchant as the triggerer, in the container's order.
        // ARC-SCRIPT-4473 (ledger IAT32): the first pile is destroyed before the merchant's new pile is made, so the new pile's get (4) and insert-item (21) see the reduced container.
        if (DestinationBudgetRefusal(sourceFirst, target is null, npc, SessionHolderKind.Npc, hero: false) is { } noRoom) return Refuse(noRoom);
        var insert = piles.Length == 0 ? PileInsert.None : RunPileInserts(scripts, piles.Select(entry => entry.Entity).ToArray(), npc, npcTriggerer: true, container, stepwise: true);
        if (insert.Failure != GameSessionFailure.None) return Refuse(insert.Failure);
        // The checks above rest on the state before the runs (the original has no refusal after the event runs); each run applies at its line.
        string? pile = target?.Entity;
        var report = new CreatedScripts { AfterSource = true };
        SessionBarterOpenResult RefuseKept(InventoryMutationResult kept) => Refuse(kept.Failure) with { Messages = kept.Messages };
        // 0x464830 creates the first pile with its coins and moves it in (0x4617F0); the later piles join it. ARC-SCRIPT-4473: with the source already changed a refusal leaves the pile on the tile (ground) and the open stands as made.
        SessionMadeItem? MakeMerchantPile(out InventoryMutationResult? refusal, int pileIndex = 0, bool slotReserved = false)
        {
            var firstCoins = piles[pileIndex].Facts.Quantity!.Value;
            return NewNpcEntry(npc, pileKind, InventoryDomain.MadeFacts(pileKind) with { Quantity = firstCoins }, npcInsert, out refusal, scripts: scripts, report: report, ground: true, record: (made, _) => _inventory.AddPile(made.Entity, firstCoins), recordsFull: GoldRecordsFull, sourceMoved: sourceFirst, slotReserved: slotReserved);
        }
        SessionBarterOpenResult SourceMovedEnd(InventoryMutationResult refusal, long movedCoins, int movedPiles)
        {
            _inventory.Identify(marked);
            Revise();
            var ended = insert.Result(new(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, Version));
            return new(GameSessionDisposition.Changed, ended.Failure != GameSessionFailure.None ? ended.Failure : refusal.Failure, (int)movedCoins, movedPiles, null, marked.Count, Version) { Messages = [.. ended.Messages, .. refusal.Messages, .. report.Messages] };
        }
        // ARC-SCRIPT-4449 (ledger IAT27; 0x572640 → 0x464830): the first pile's insert-item (21) runs at its line before the merchant's new pile is made.
        if (insert.Line is not null)
        {
            PileLineInsert(insert, piles[0].Entity, npc);
            if (insert.Runs!.Failure != GameSessionFailure.None) return RefuseKept(insert.Refused(RejectItem(insert.Runs.Failure)));
        }
        // The merchant's pile is looked up after the first event (0x464830): a pile the run gave it is the one that grows.
        if (insert.Line is not null)
        {
            target = NpcPile(npc);
            pile = target?.Entity;
        }
        if (piles.Length > 0 && target is null && !sourceFirst)
        {
            var created = MakeMerchantPile(out var refusal);
            if (created is null) return RefuseKept(insert.Refused(refusal!.Value));
            pile = created.Value.Entity;
            if (identify) marked.Add(pile);
        }
        if (insert.Line is not null)
        {
            // Each pile finishes before the next is looked up: 21, the pile is destroyed (its remove-item, the container as the triggerer, runs inside), then the merchant's pile is read again and grows; a later pile's 21 reads what the earlier ones did.
            var movedCoins = 0L;
            var movedPiles = 0;
            InventoryMutationResult? refusedPile = null;
            var running = target?.Quantity ?? 0;
            // The merchant's pile made before the loop (the source not changed first) holds the first pile's coins already.
            var freshFirst = !sourceFirst && target is null;
            for (var index = 0; index < piles.Length; index++)
            {
                var entry = piles[index];
                if (index > 0)
                {
                    PileLineInsert(insert, entry.Entity, npc);
                    if (insert.Runs!.Failure != GameSessionFailure.None) break;
                }
                // ARC-SCRIPT-4537 (ledger IAT32): a pile's insert-item run may have filled the gold record store: the merchant's new pile could not be recorded after the container's pile is gone, so the pile stays where it is (the open goes on with
                // the next pile, as for any refused merchant pile) instead of its coins being lost.
                if (sourceFirst && target is null && pile is null &&
                    GoldRecordCount - (_inventory.Piles.ContainsKey(entry.Entity) ? 1 : 0) >= _limits.MaxGoldRecords)
                {
                    refusedPile ??= RejectItem(GameSessionFailure.BudgetExceeded);
                    continue;
                }
                // ARC-SCRIPT-4547 (ledger IAT32): the pile's remove-item (28) run may fill the record store as well: the merchant's new pile's record is held from before the removal (NewNpcEntry takes it over), so its coins are never lost.
                var holdSlot = sourceFirst && target is null && pile is null;
                void RemovePile()
                {
                    if (container is not null) PileLineRemoval(insert, entry.Entity, container);
                    if (!PileGone(insert, entry.Entity)) DestroyObject(entry.Entity);
                }
                if (holdSlot) ChangeSourceHolding(gold: true, RemovePile);
                else RemovePile();
                movedCoins += entry.Facts.Quantity!.Value;
                movedPiles++;
                // ARC-SCRIPT-4505 (0x572640 ignores the answer of 0x464830 and looks for the next pile): a merchant pile that could not be made does not end the open; the next pile makes it again (with the get and insert check run again).
                var madeNow = freshFirst && index == 0;
                var onTile = false;
                if (sourceFirst && target is null && pile is null)
                {
                    report.OnGround = false;
                    var created = MakeMerchantPile(out var refusal, index, slotReserved: true);
                    if (created is null) refusedPile ??= refusal!.Value;
                    else
                    {
                        pile = created.Value.Entity;
                        madeNow = true;
                        // A pile that lies on the tile is not in the merchant's list: the next pile makes a new one (0x572640 looks the merchant's gold up again).
                        onTile = report.OnGround;
                        if (identify) marked.Add(pile);
                    }
                }
                if (pile is not null && !IsItemDestroyed(pile))
                {
                    // The new pile of the first move holds nothing yet; an existing one is read as the runs left it (a pile a script destroyed is not written).
                    if (madeNow) running = _inventory.Piles[pile];
                    else
                    {
                        var held = NpcPile(npc) is { } now && now.Entity == pile ? now.Quantity : running;
                        running = _inventory.PayIntoPile(pile, held, Math.Min(entry.Facts.Quantity!.Value, int.MaxValue - held));
                    }
                }
                Revise();
                if (onTile) pile = null;
                if (insert.Runs!.Failure != GameSessionFailure.None) break;
            }
            _inventory.Identify(marked);
            Revise();
            var end = insert.Result(new(GameSessionDisposition.Changed, GameSessionFailure.None, null, null, Version));
            var endFailure = end.Failure != GameSessionFailure.None ? end.Failure : report.Failure != GameSessionFailure.None ? report.Failure : refusedPile?.Failure ?? GameSessionFailure.None;
            return new(GameSessionDisposition.Changed, endFailure, (int)movedCoins, movedPiles, pile, marked.Count, Version) { Messages = [.. end.Messages, .. report.Messages, .. refusedPile?.Messages ?? []] };
        }
        foreach (var entry in piles) DestroyObject(entry.Entity);
        if (sourceFirst && target is null)
        {
            // No pile of the container has a script: the piles are gone before the merchant's new pile is made.
            var created = MakeMerchantPile(out var refusal);
            if (created is null) return SourceMovedEnd(refusal!.Value, coins, piles.Length);
            pile = created.Value.Entity;
            if (identify) marked.Add(pile);
        }
        if (pile is not null && !IsItemDestroyed(pile)) _inventory.PayIntoPile(pile, target?.Quantity ?? 0, (int)coins);
        _inventory.Identify(marked);
        Revise();
        return new(GameSessionDisposition.Changed, report.Failure, (int)coins, piles.Length, pile, marked.Count, Version) { Messages = [.. insert.Runs?.Messages ?? [], .. report.Messages] };
    }

    /// <summary>ARC-WORLD-090: whether the session marked the item identified (item flag 0x1 a barter window set); the item's own
    /// stored flag is the host's. Throws for an invalid entity id.</summary>
    public bool QueryItemIdentified(string item)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(item)) throw new ArgumentException("Invalid entity id.", nameof(item));
        return _inventory.Identified.Contains(item);
    }

    /// <inheritdoc cref="BarterTrades.BarterBuy"/>
    public InventoryMutationResult BarterBuy(GameSessionVersion expected, string npc, string item, int count, int unitPrice, SessionItemKind newStackKind,
        SessionItemKind pileKind, SessionInsertCheck heroInsert, SessionInsertCheck npcInsert, ISessionItemScriptHost? scripts = null, string? container = null,
        bool wornItem = false, SessionNpcWieldScripts? npcWearer = null) =>
        _trades.BarterBuy(expected, npc, item, count, unitPrice, newStackKind, pileKind, heroInsert, npcInsert, scripts, container, wornItem, npcWearer);

    /// <inheritdoc cref="BarterTrades.BarterSell"/>
    public InventoryMutationResult BarterSell(GameSessionVersion expected, string npc, string item, int count, int unitPrice, SessionItemKind newStackKind,
        SessionInsertCheck npcInsert, string? container = null, bool identify = false, ISessionItemScriptHost? scripts = null, int? cell = null) =>
        _trades.BarterSell(expected, npc, item, count, unitPrice, newStackKind, npcInsert, container, identify, scripts, cell);

    /// <summary>
    /// ARC-UI-2138 (0x575360 → 0x5788C0 → 0x578EA0 with the location 1000 + slot, executor 0x461810 → 0x461CA0 → 0x466640, ledger IW35, BW5): the hero's item, worn or in its pack, is sold onto a slot of the merchant's doll and the merchant
    /// wears it. <see cref="BarterSell"/>'s sale of one whole item into the NPC itself (never the substitute container: the executor puts a slot location on the merchant, 0x57934B), then the NPC's worn record names the item in <paramref name="slot"/>
    /// (the record a dressed NPC keeps, ARC-WORLD-103; for an NPC the session never dressed it starts from what its map data has worn), in the sale's one revision. The wear test (0x464D20) is the caller's, as <see cref="QueryWearRefusal"/>'s is for the hero. Refused
    /// before any effect: a slot that is not a wear slot or that the NPC's list shows filled (the original puts the item back, no swap for an NPC), a first worn record past the saved budget, and an item the session cannot wear for the NPC: one with item spells (<see cref="GameSessionFailure.ItemEffectUnsupported"/>; NOT READY: the NPC's item spells are not modelled, as in its best-items wield) or one with item event
    /// scripts on the move when the host gives no script host or no wield context of the merchant (<see cref="GameSessionFailure.ItemScriptUnsupported"/>). ARC-UI-2159: with them the hero's removal runs (wield off, remove item; the hero the wearer) and the merchant's wield on (24)
    /// and insert item (21) run (<paramref name="npcWearer"/>: the merchant is their wearer and triggerer, its effect list the runs change), (ARC-SCRIPT-4094, ledger IAT50: after the move, each at its lines, the hero's runs first). ARC-UI-2570: with <paramref name="triggers"/> an item with item spells is worn too (IT8): the hero's removal steps in the move (<see cref="NpcTakeSpells"/>), then the merchant's pickup and wear (<see cref="InventoryMutationResult.ItemSpells"/>); without a host that knows the item it is refused (<see cref="GameSessionFailure.ItemEffectUnsupported"/>). The art and light of the wear come from the worn record (ARC-RENDER-4176, ARC-MAGIC-1561) and the re-wield flag from the insert (ARC-WORLD-1284).
    /// The room test the executor runs for the NPC (0x466510, its carry weight: code 1, no grid room for a slot) is <paramref name="npcInsert"/>. A sale refused in the sale rules leaves the NPC's record as it was; a payment refused after the move leaves the item on the NPC's slot, as the original leaves a moved item.
    /// </summary>
    public InventoryMutationResult BarterSellWorn(GameSessionVersion expected, string npc, string item, EquipmentSlot slot, SessionWearableItem wearable, int unitPrice,
        SessionItemKind newStackKind, SessionInsertCheck npcInsert, bool identify = false, ISessionItemScriptHost? scripts = null, SessionNpcWieldScripts? npcWearer = null,
        ISessionItemTriggers? triggers = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(wearable);
        ArgumentNullException.ThrowIfNull(npcInsert);
        if (!SessionValidation.Entity(npc) || !SessionValidation.Entity(item) || !Enum.IsDefined(slot)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!KnownNpc(npc)) return RejectItem(GameSessionFailure.UnknownHolder);
        if (EquipmentRules.WearSlot(wearable.Item) is not { } own || own != slot && !(own is EquipmentSlot.Ring1 && slot is EquipmentSlot.Ring2)) return RejectItem(GameSessionFailure.InvalidEquipment);
        // ARC-UI-2159 (IE4): an item with item event scripts is worn by the merchant through the item script host, as the NPC best-items wield does (the merchant is the wearer and the triggerer of the wield on and insert item runs); without the host or the
        // merchant's wield context the sale is refused.
        var points = EquipmentDomain.MovePoints(wearable.ScriptPoints);
        if (points.Count > 0 && (scripts is null || npcWearer is null)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // ARC-UI-2570 (IW35, IT8): an item with item spells is worn by the merchant through the item trigger host (the hero's unwear and remove steps, the merchant's pickup and wear); without a host that knows it the sale is refused.
        var heroMarked = _equipment.SlotOf(item) is { } markedSlot && _equipment.Worn[markedSlot].ItemSpells;
        if ((wearable.HasItemSpells || heroMarked) && triggers?.Supports(item) != true) return RejectItem(GameSessionFailure.ItemEffectUnsupported);
        var spelled = triggers is not null && (wearable.HasItemSpells || HasItemRuns(item));
        if (QueryHolderItems(npc) is not { } listed) return RejectItem(GameSessionFailure.UnknownHolder);
        var record = new SortedDictionary<EquipmentSlot, string>();
        foreach (var held in listed)
            if (held.Facts.Worn && held.Facts.InventoryLocation is >= (int)EquipmentSlot.Helmet and <= (int)EquipmentSlot.Boots) record[(EquipmentSlot)held.Facts.InventoryLocation] = held.Entity;
        if (record.ContainsKey(slot)) return RejectItem(GameSessionFailure.InvalidEquipment);
        var before = _inventory.WornBy(npc);
        if (!_inventory.CanDress(npc)) return RejectItem(GameSessionFailure.BudgetExceeded);
        record[slot] = item;
        var hadBodyArt = _inventory.NpcBodyArt.Contains(npc);
        var hadWornLight = _inventory.NpcWornLight.Contains(npc);
        SetNpcWorn(npc, record, wearable.Item.Light != 0);
        var written = new SortedDictionary<EquipmentSlot, string>(record);
        InventoryMutationResult result;
        try
        {
            result = _trades.SellCore(expected, npc, item, 1, unitPrice, newStackKind, npcInsert, null, identify, scripts,
                points.Count > 0 ? new NpcWearer(npc, npcWearer!.Target, NpcStatsOverSheet(npc, npcWearer.Stored)) : null, points, triggers);
        }
        catch
        {
            // A host callback that throws leaves the item with the hero: the record is as it was.
            _inventory.UndoDress(npc, before, hadBodyArt, hadWornLight);
            throw;
        }
        // A payment that failed after the move leaves the item on the slot and its spell steps still run (the move happened).
        if (spelled && _inventory.NpcOf(item) == npc)
        {
            // ARC-UI-2570 (0x4CBAA0 and the wield hook's 0x4CB7D0, IT8): the merchant's steps follow the move, which made the hero's, and the scripts; they run only while it still holds the item.
            result = result with { ItemSpells = [.. result.ItemSpells, triggers!.Fire(ItemSpellTriggerRules.Pickup, item, npc), triggers.Fire(ItemSpellTriggerRules.Wear, item, npc)], Version = Version };
        }
        // The item reached the NPC's list (a sale, or a payment that failed after the move): it stays on the slot; else the record is as it was. A record the merchant's runs changed at their lines (ARC-SCRIPT-4094: one that destroyed the sold item) keeps
        // their changes and only loses the sold item.
        if (_inventory.NpcOf(item) != npc && _inventory.WornBy(npc) is { } now)
        {
            if (now.SequenceEqual(written)) _inventory.UndoDress(npc, before, hadBodyArt, hadWornLight);
            else if (now.TryGetValue(slot, out var worn) && worn == item) _inventory.TakeOff(npc, slot);
        }
        return result;
    }

    /// <inheritdoc cref="GambleDomain.QueryGamblingRoll"/>
    public int? QueryGamblingRoll() => _gambling.QueryGamblingRoll();
    /// <inheritdoc cref="GambleDomain.EnsureGamblingRoll"/>
    public GameSessionMutationResult EnsureGamblingRoll(GameSessionVersion expected) => _gambling.EnsureGamblingRoll(expected);
    /// <inheritdoc cref="GambleDomain.Gamble"/>
    public SessionGambleResult Gamble(GameSessionVersion expected, SessionGambleBet bet, SessionInsertCheck heroInsert, SessionInsertCheck npcInsert, ISessionItemScriptHost? scripts = null, SessionGambleThrow? thrown = null) =>
        _gambling.Gamble(expected, bet, heroInsert, npcInsert, scripts, thrown);
    /// <inheritdoc cref="GambleDomain.ThrowGamblingBet"/>
    public SessionGambleThrow ThrowGamblingBet(GameSessionVersion expected, int merchantLevel) => _gambling.ThrowGamblingBet(expected, merchantLevel);

    // What a bet asks back.
    SkillCheckRequest IGamblePort.HeroSkillRequest(Skill skill) => HeroSkillRequest(skill, null);
    SessionAttemptCheck IActionChancePort.Stake(int merchantLevel) =>
        _hero is null || _life.Hero is null || HeroDead() ? new(GameSessionFailure.GamblingUnavailable)
        : merchantLevel is < 0 or > SkillRules.MaxLevel ? new(GameSessionFailure.InvalidItem)
        : new(GameSessionFailure.None, _gambling.StakeRequest(merchantLevel, null));
    bool IGamblePort.HeroDead() => HeroDead();
    InventoryMutationResult IGamblePort.TakeGold(string npc, int count, string pile, ISessionItemScriptHost? scripts) => TakeGoldFromNpc(Version, npc, count, pile, scripts);

    // What the trades ask back.
    DurabilityDomain IBarterPort.Durability => _durability;
    int IBarterPort.GoldRecordCount => GoldRecordCount;
    InventoryMutationResult IBarterPort.TakeItem(string npc, string item, SessionInsertCheck check, ISessionItemScriptHost? scripts, bool worn, SessionNpcWieldScripts? npcWearer) =>
        TakeItemFromNpc(Version, npc, item, check, scripts, unwield: worn, npcWearer: npcWearer);
    InventoryMutationResult IBarterPort.TakeUnits(string npc, string stack, int count, SessionItemKind newStackKind, SessionInsertCheck check, ISessionItemScriptHost? scripts) =>
        TakeAmmoFromNpc(Version, npc, stack, count, newStackKind, check, scripts);
    InventoryMutationResult IBarterPort.TakeFromContainer(string container, string item, bool stack, int count, SessionItemKind newStackKind, SessionInsertCheck check, ISessionItemScriptHost? scripts) =>
        TakeFromContainer(container, item, stack, count, newStackKind, check, scripts);
    InventoryMutationResult IBarterPort.GiveItemTo(string holder, SessionHolderKind kind, string item, SessionInsertCheck check, bool identify, ISessionItemTriggers? triggers, ISessionItemScriptHost? scripts,
        NpcWearer? slotWearer, IReadOnlyList<int>? slotPoints, int? cell) => GiveItemTo(holder, kind, item, check, identify, triggers, scripts, slotWearer, slotPoints, cell);
    InventoryMutationResult IBarterPort.GiveUnitsTo(string holder, SessionHolderKind kind, string stack, int count, SessionItemKind newStackKind, SessionInsertCheck check, ISessionItemScriptHost? scripts) =>
        GiveAmmoTo(holder, kind, stack, count, newStackKind, check, scripts);
    InventoryMutationResult IBarterPort.PayNpc(string npc, int coins, SessionItemKind pileKind, SessionInsertCheck check, ISessionItemScriptHost? scripts) => GiveGoldToNpc(Version, npc, coins, pileKind, check, scripts);
    InventoryMutationResult IBarterPort.PayHero(string npc, int coins, ISessionItemScriptHost? scripts) => TakeGoldFrom(Version, npc, coins, null, scripts, salePayment: true);
    GameSessionFailure IBarterPort.PaymentScriptRefusal(ISessionItemScriptHost? scripts, string pile, string? emptied) =>
        RunPileInsert(scripts, pile, SessionEventKinds.PlayerEntity, npcTriggerer: false, emptied, probe: true) is { Failure: not GameSessionFailure.None } probe ? probe.Failure
            : scripts is null && FreshHeroGoldScripted() ? GameSessionFailure.ItemScriptUnsupported : GameSessionFailure.None;

    // ARC-WORLD-090: an item or units of a stack out of the container's current list to the hero (TakeItemFromNpc's and TakeAmmoFromNpc's
    // rules with the container as holder).
    private InventoryMutationResult TakeFromContainer(string container, string item, bool stack, int count, SessionItemKind newStackKind,
        SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts)
    {
        var seed = _inventory.Seeds[_actor.Map];
        if (stack)
        {
            if (newStackKind.Type != SessionItemType.Ammo) return RejectItem(GameSessionFailure.InvalidAmmo);
            var source = ContainerStacks(container).First(pair => pair.Stack.Entity == item).Stack;
            if (source.Units < count) return RejectItem(GameSessionFailure.AmmoShort);
            // ARC-SCRIPT-2855 (AM4): the container's stack's insert-item script runs first with the hero as the triggerer.
            var hero = HeroStackOfType(source.AmmoType);
            if (UnitsRefusal(source, count, hero) is { } bad) return RejectItem(bad);
            var sourceFirst = SourceFirst(scripts, SessionEventKinds.PlayerEntity, hero: true);
            if (DestinationBudgetRefusal(sourceFirst, hero is null, SessionEventKinds.PlayerEntity, SessionHolderKind.Npc, hero: true) is { } noRoom) return RejectItem(noRoom);
            var insert = RunPileInsert(scripts, source.Entity, SessionEventKinds.PlayerEntity, npcTriggerer: false, source.Units == count ? container : null);
            if (insert.Failure != GameSessionFailure.None) return insert.Refused(RejectItem(insert.Failure));
            var report = new CreatedScripts { AfterSource = true };
            return MoveUnits(source, count, hero, hero is null ? () => NewHeroStack(newStackKind, source.AmmoType, count, insertCheck, scripts, report, sourceFirst) : null, insert, report, () => HeroStackOfType(source.AmmoType), sourceFirst);
        }
        if (_inventory.Lists.IsContainer(container) && _inventory.AddedTo(container).FirstOrDefault(added => added.Entity == item) is { Entity: not null } added)
            return Take(seed, new(item, _inventory.AddedFacts(added)), container, insertCheck, scripts);
        if (!seed.HolderOf.TryGetValue(item, out var of) || of != container || _inventory.Taken.Contains(item) || DroppedCell(_actor.Map, seed, item) is not null)
            return RejectItem(GameSessionFailure.ItemNotAvailable);
        return Take(seed, new(item, _inventory.WithAmmo(item, seed.Items[item].Facts)), container, insertCheck, scripts);
    }

    // ARC-WORLD-090: GiveAmmoToNpc's move into an NPC or a container (whose first stack of the prototype grows, R5773-2).
    private InventoryMutationResult GiveAmmoTo(string holder, SessionHolderKind kind, string stack, int count, SessionItemKind newStackKind, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts = null)
    {
        if (kind == SessionHolderKind.Npc) return GiveAmmoToNpc(Version, holder, stack, count, newStackKind, insertCheck, scripts);
        if (newStackKind.Type != SessionItemType.Ammo) return RejectItem(GameSessionFailure.InvalidAmmo);
        if (!HeroHeld().Any(held => held.Entity == stack && held.Kind.Type == SessionItemType.Ammo)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        var source = _inventory.Ammo[stack];
        if (count == 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, Version);
        if (source.Units < count) return RejectItem(GameSessionFailure.AmmoShort);
        // ARC-SCRIPT-2855 (AM4): the hero's stack's insert-item script runs first with the container as the triggerer (no critter: the hero's reading of a printed line).
        var into = ContainerStackOf(holder, newStackKind.Prototype);
        if (UnitsRefusal(source, count, into) is { } bad) return RejectItem(bad);
        var sourceFirst = SourceFirst(scripts, holder, hero: false);
        if (DestinationBudgetRefusal(sourceFirst, into is null, holder, kind, hero: false) is { } noRoom) return RejectItem(noRoom);
        var insert = RunPileInsert(scripts, source.Entity, holder, npcTriggerer: false, source.Units == count ? SessionEventKinds.PlayerEntity : null);
        if (insert.Failure != GameSessionFailure.None) return insert.Refused(RejectItem(insert.Failure));
        var report = new CreatedScripts { AfterSource = true };
        return _mapPiles.Given(holder, MoveUnits(source, count, into, into is null ? () => NewNpcStack(holder, newStackKind, source.AmmoType, count, insertCheck, kind, scripts, report, ground: true, sourceMoved: sourceFirst) : null, insert, report, () => ContainerStackOf(holder, newStackKind.Prototype), sourceFirst), grown: into is not null);
    }
}
