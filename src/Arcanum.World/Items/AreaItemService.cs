using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation;

namespace Arcanum.World;

/// <summary>One line of an item service window: the hero's item, its text, and the quote the window would make for it now.</summary>
public sealed record AreaItemServiceLine(string Entity, string Text, ItemServiceQuote Quote);

/// <summary>What a rest of the pointer or a click on an item did (ledger R6387-1, R6387-2).</summary>
public enum AreaItemServiceAction
{
    /// <summary>The pointer rested on a new item: it is remembered and quoted (the quote may be a refusal), nothing is paid.</summary>
    Quoted,
    /// <summary>A click on an item whose quote was refused with no price kept: nothing is paid.</summary>
    Refused,
    /// <summary>A click with a kept price above the hero's gold: the "no money" line, nothing is done.</summary>
    NoMoney,
    /// <summary>The service ran and was paid.</summary>
    Done,
    /// <summary>The service ran but the payment was refused (full records), or the service itself was refused (the session's own refusal).</summary>
    Failed,
    /// <summary>Nothing happened (not one of the hero's items, or no skills of the NPC for a repair).</summary>
    None,
}

/// <summary>The outcome of one click: the action, the quote the click made, the gold paid, the item's condition after a repair (null otherwise) and
/// the window's message (PROJECT text: the generated NPC lines are not loaded; the line range is in the quote).</summary>
public sealed record AreaItemServiceStep(AreaItemServiceAction Action, ItemServiceQuote? Quote, int Paid, ItemCondition? Condition, string Text);

/// <summary>The window's state: the service, the NPC's name, the hero's gold, its items with their quotes, the selected item, the kept price and the message.</summary>
public sealed record AreaItemServiceView(ItemServiceKind Kind, string Npc, int HeroGold, IReadOnlyList<AreaItemServiceLine> Items, string? Selected,
    int KeptPrice, string Message);

/// <summary>
/// ARC-UI-1731 (contract docs/world/item-service-runtime.md, ledger IS1–IS6): the model of the item identify window (the inventory window in
/// mode 5, opened by the dialog action <c>ii</c>) and the item repair window (mode 6, <c>ri</c>): the hero's items over the session, the
/// original's rule (0x573850: the resting pointer quotes, one click pays, ledger IS3),
/// the identify price 100 (0x5786C0) and the repair quote of the NPC repairer (0x578760, <see cref="ItemDurabilityRules.RepairQuote"/>), the
/// forced repair run of the NPC (0x4C8E60, <see cref="GameSessionOwner.RepairForService"/>) and the payment to the NPC
/// (<see cref="GameSessionOwner.GiveGoldToNpc"/>). The price the window keeps between two quotes follows <see cref="ItemRuleProfile.ServiceKeepsStalePrice"/>.
/// Not modelled: the original look of the window (a diagnostic list in the viewer), the generated NPC lines' text, the round view, the
/// network branches (a client sends a request).
/// </summary>
public sealed class AreaItemService
{
    private readonly AreaBarter _barter;
    private readonly Func<(SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?> _npc;
    private string? _selected;
    private int _price = ItemServiceRules.NoPrice;
    private string _message = string.Empty;
    private readonly Func<int, int, int?, string?>? _npcLine;
    private readonly Func<int, string?>? _classLine;

    /// <param name="barter">The item model of the NPC's own trade window (the hero's items, their facts and the NPC as merchant).</param>
    /// <param name="npc">The NPC's levelled sheet and effect modifiers for its Repair skill (null: unknown, a repair is not offered).</param>
    /// <param name="npcLine">ARC-UI-1765: the speaker's generated plain NPC line of a message range (first, last) with the price its <c>%d</c> takes (null: none), or null when it cannot be said; the
    /// window's quote line (0x5786C0, 0x578760). Without it, or when it says nothing, the window prints its PROJECT text.</param>
    /// <param name="classLine">ARC-UI-1765: the speaker's generated class line of a group (the "no money" line, group 2000), or null when it cannot be said.</param>
    public AreaItemService(AreaBarter barter, ItemServiceKind kind, Func<(SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)?> npc,
        Func<int, int, int?, string?>? npcLine = null, Func<int, string?>? classLine = null)
    {
        _barter = barter ?? throw new ArgumentNullException(nameof(barter));
        _npc = npc ?? throw new ArgumentNullException(nameof(npc));
        _npcLine = npcLine;
        _classLine = classLine;
        Kind = kind;
    }

    public ItemServiceKind Kind { get; }
    public AreaBarterMerchant Merchant => _barter.Merchant;

    /// <summary>What the last rest or click did; null before the first.</summary>
    public AreaItemServiceStep? Last { get; private set; }

    /// <inheritdoc cref="AreaBarter.State"/>
    public (GameSessionVersion Version, GameRules Rules) State => _barter.State;

    /// <summary>Whether the window opens: a living hero, as the original's open (only a null, dead or non-PC player refuses).</summary>
    public static bool HeroCanUse(GameSessionOwner session) => AreaBarter.HeroCanTrade(session);

    /// <summary>The window's lines now.</summary>
    public AreaItemServiceView View()
    {
        var items = _barter.View().Hero.Select(line => new AreaItemServiceLine(line.Entity, line.Text, QuoteOf(line.Entity, line.Kind, out _) ?? default)).ToArray();
        return new(Kind, Merchant.Name, _barter.Session.QueryGold(), items, _selected, _price, _message);
    }

    /// <summary>
    /// The pointer rested on an item, or on none (ledger R6387-1). A new item is remembered and quoted (<see cref="ItemServiceRules.KeptPrice"/> keeps the price); the same item again does nothing;
    /// an empty place forgets the item, its quote line and the price. Null when nothing changed.
    /// </summary>
    /// <remarks>Executable: the still-pointer branch (type 0, code 7) of the handler 0x573850 in its modes 5 and 6.</remarks>
    public AreaItemServiceStep? Rest(string? entity)
    {
        if (entity == _selected) return null;
        _selected = entity;
        if (entity is null)
        {
            _price = ItemServiceRules.NoPrice;
            return Report(new(AreaItemServiceAction.None, null, 0, null, string.Empty));
        }
        return Quote(entity, out _, out var refused) is { } quote ? Report(new(AreaItemServiceAction.Quoted, quote, 0, null, GeneratedQuote(quote) ?? ProjectText(quote))) : Report(refused!);
    }

    /// <summary>
    /// One click on an item (ledger R6387-2): it is quoted again, remembered or not, and with a kept price above 0 paid for at once: a price above the hero's gold is the "no money" line; else the
    /// service runs on the item (identify marks it, repair is the NPC's forced run) and the hero pays the price to the NPC. The kept price is then cleared whatever happened, and the quote line by
    /// <see cref="ItemRuleProfile.ServiceClickClearsLine"/>. <paramref name="ofReply"/>: the release of the reply click that opened the window (<see cref="ItemRuleProfile.ServiceReplyReleasePays"/>).
    /// </summary>
    /// <remarks>Executable: the left release of the handler 0x573850 in its modes 5 and 6 (registered as <c>AreaInventoryDrag.Release</c> for the own window); the "no money" line is the class line generator 0x413910.</remarks>
    public AreaItemServiceStep Click(string entity, bool ofReply = false)
    {
        var profile = _barter.Session.Rules.Items;
        if (ofReply && !profile.ServiceReplyReleasePays)
            return Rest(entity) ?? new(AreaItemServiceAction.None, null, 0, null, _message);
        if (Quote(entity, out var line, out var refused) is not { } quote) return Report(refused!);
        // Every click quotes the item again (0x573850 calls the quote before it looks at the kept price): one generated line, one draw.
        var text = GeneratedQuote(quote) ?? ProjectText(quote);
        var price = _price;
        _price = ItemServiceRules.NoPrice;
        var step = price <= 0 ? new(AreaItemServiceAction.Refused, quote, 0, null, text)
            : _barter.Session.QueryGold() < price ? new(AreaItemServiceAction.NoMoney, quote, 0, null,
                _classLine?.Invoke(ItemServiceRules.NoMoneyGroup) is { Length: > 0 } said ? said : $"not enough money (class line {ItemServiceRules.NoMoneyGroup}): {price} gold wanted")
            : Perform(entity, line!, quote, price);
        if (!profile.ServiceClickClearsLine) _selected = entity;
        // The window has no line for a paid service, so the quote line goes in both settings; only the diagnostic list, which has no generated lines, says what ran.
        var cleared = _npcLine is not null && (profile.ServiceClickClearsLine || step.Action == AreaItemServiceAction.Done);
        return Report(step, cleared ? string.Empty : null);
    }

    // Quotes an item and keeps its price, or gives null and the step that says why there is no quote.
    private ItemServiceQuote? Quote(string entity, out AreaBarterLine? line, out AreaItemServiceStep? refused)
    {
        refused = null;
        line = _barter.View().Hero.FirstOrDefault(item => item.Entity == entity) ?? CoinPile(entity);
        string? failure = "not one of the hero's items";
        if (line is not null && QuoteOf(entity, line.Kind, out failure) is { } quote)
        {
            _price = ItemServiceRules.KeptPrice(_price, quote, _barter.Session.Rules.Items);
            return quote;
        }
        refused = new(AreaItemServiceAction.None, null, 0, null, failure ?? "no quote");
        return null;
    }

    // ARC-UI-1907 (IS4, IS6): the hero's coin pile is an item of type 8 to the original's picker (0x575FA0 tests no type) and its quote functions (no type filter),
    // so a press on it is quoted like any item. The pile is not in the barter list (gold is the hero's coin count), so its line is made from the gold kind.
    private AreaBarterLine? CoinPile(string entity) =>
        entity == SessionHeroGrid.GoldEntity && _barter.Session.QueryGold() > 0
            ? new(entity, $"gold ×{_barter.Session.QueryGold()}", 1, new TradeQuote(0, TradeRefusal.None), 0, _barter.GoldPileKind)
            : null;

    private AreaItemServiceStep Perform(string entity, AreaBarterLine line, ItemServiceQuote quote, int price)
    {
        var session = _barter.Session;
        ItemCondition? condition = null;
        // The coin pile is no tracked item (gold is the coin count): an identify on it stores nothing (the pile's flag is not kept), a repair on it runs the invocation (two draws)
        // and mends nothing; the stale-price confirmation (IS5) then pays.
        if (Kind == ItemServiceKind.Identify && entity == SessionHeroGrid.GoldEntity) { }
        else if (Kind == ItemServiceKind.Identify)
        {
            var marked = session.MarkItemIdentified(session.Version, entity);
            if (marked.Disposition == GameSessionDisposition.Rejected) return new(AreaItemServiceAction.Failed, quote, 0, null, $"identify refused: {marked.Failure}");
        }
        else
        {
            if (_npc() is not { } npc || _barter.ItemFacts(entity, line.Kind).Baseline is not { } baseline)
                return new(AreaItemServiceAction.Failed, quote, 0, null, "repair refused: no data of the repairer or the item");
            var repaired = session.RepairForService(session.Version, Merchant.Entity, npc.Loaded, npc.Modifiers, entity, baseline);
            if (repaired.Disposition == GameSessionDisposition.Rejected) return new(AreaItemServiceAction.Failed, quote, 0, null, $"repair refused: {repaired.Failure}");
            condition = repaired.Condition;
        }
        var paid = session.GiveGoldToNpc(session.Version, Merchant.Entity, price, _barter.GoldPileKind, _barter.MerchantCoinsInsertCheck);
        var verb = Kind == ItemServiceKind.Identify ? "identified" : condition is null ? "repair run" : "repaired";
        if (paid.Disposition == GameSessionDisposition.Rejected)
            return new(AreaItemServiceAction.Failed, quote, 0, condition, $"{verb}, but the payment was refused: {paid.Failure}");
        return new(AreaItemServiceAction.Done, quote, price, condition, $"{verb} {line.Text} for {price} gold");
    }

    // The quote of an item now, or null with the reason (a repair without the NPC's skills).
    private ItemServiceQuote? QuoteOf(string entity, SessionItemKind kind, out string? failure)
    {
        failure = null;
        var facts = _barter.ItemFacts(entity, kind);
        if (Kind == ItemServiceKind.Identify) return ItemServiceRules.Identify(facts.Identified);
        if (_npc() is not { } npc) { failure = "no skills of the repairer"; return null; }
        var session = _barter.Session;
        var training = (RepairTraining)(int)session.QueryNpcSkills(npc.Loaded, npc.Modifiers)[Skill.Repair].Training;
        var (haggle, haggleTraining) = _barter.HeroHaggle();
        // 0x461F80 with the unchecked flag: the PC's sale price to the repairer, before the damage scaling the quote applies itself.
        var price = TradeRules.UncheckedSalePrice(new(facts.Worth, facts.Stored, facts.Item?.Flags ?? 0, facts.Condition, false, kind.Type == SessionItemType.Gold),
            new(Merchant.Multiplier, haggle, haggleTraining));
        return ItemServiceRules.Repair(ItemDurabilityRules.RepairQuote(facts.Condition, price, training, session.Rules.Items));
    }

    // The window's message is the step's text, or <paramref name="shown"/> where the line differs from what the step, the log and the diagnostic list say.
    private AreaItemServiceStep Report(AreaItemServiceStep step, string? shown = null)
    {
        (_message, Last) = (shown ?? step.Text, step);
        return step;
    }

    // The quote line: the speaker's generated line of the quote's range (the price goes into a quote's %d, a refusal's line is copied as it is: 0x5786C0 formats the identify quote with
    // 0x589BD0, 0x414540 copies the identified line), else the PROJECT text.
    private string? GeneratedQuote(ItemServiceQuote quote) =>
        _npcLine?.Invoke(quote.LineFirst, quote.LineLast, quote.Quoted ? quote.Price : null) is { Length: > 0 } said ? said : null;

    private string ProjectText(ItemServiceQuote quote) => quote.Status switch
    {
        ItemServiceStatus.Quoted => $"{(Kind == ItemServiceKind.Identify ? "identify" : "repair")} for {quote.Price} gold: click the item to pay",
        ItemServiceStatus.AlreadyIdentified => "already identified",
        ItemServiceStatus.NothingToRepair => "nothing to repair",
        _ => "a broken item: only a master of Repair mends it",
    };
}
