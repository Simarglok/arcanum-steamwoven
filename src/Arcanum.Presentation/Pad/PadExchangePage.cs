using System.Globalization;
using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the pad orders on the exchange screen. Each is a request the open window makes.</summary>
public enum PadExchangeOrder
{
    Take, Give,
    /// <summary>Their thing is taken and worn on a place of the hero's body.</summary>
    Wear,
    TakeAll,
    /// <summary>The bag is put in order; it names no thing.</summary>
    Arrange,
    /// <summary>Coins are staked for a merchant's thing.</summary>
    Stake,
    /// <summary>The hero's thing is planted in the pocket the window shows; their thing is taken out of it by <see cref="Take"/>.</summary>
    Plant,
}

/// <summary>The orders that are a release of the mouse in the open window.</summary>
public static class PadExchangeReleases
{
    /// <summary>The release the mouse would make: a move is a right release, wearing is a drag onto the body. Null for an order that is none.</summary>
    /// <param name="trade">The window is the one of trade, which shows a companion's belongings too.</param>
    public static AreaInventoryDrop? Of(PadExchangeOrder order, bool trade, string item, EquipmentSlot? slot) => order switch
    {
        PadExchangeOrder.Take => new(trade ? AreaInventoryDropKind.Buy : AreaInventoryDropKind.Take, new(item, null, 0) { Partner = true }) { Quick = true },
        PadExchangeOrder.Give => new(trade ? AreaInventoryDropKind.Sell : AreaInventoryDropKind.Give, new(item, null, 0)) { Quick = true },
        PadExchangeOrder.Wear => new(trade ? AreaInventoryDropKind.BuyWear : AreaInventoryDropKind.TakeWear, new(item, null, 0) { Partner = true }, Slot: slot),
        PadExchangeOrder.Plant when !trade => new(AreaInventoryDropKind.Plant, new(item, null, 0)) { Quick = true },
        PadExchangeOrder.Stake when trade => new(AreaInventoryDropKind.Gamble, new(item, null, 0) { Partner = true }),
        _ => null,
    };
}

/// <summary>One of the hero's companions, as the line of names shows him.</summary>
/// <param name="Opens">He lets the hero see his belongings.</param>
public sealed record PadExchangeCompanion(string Entity, string Name, bool Opens);

/// <summary>What the exchange screen asks of the game and orders it.</summary>
public interface IPadExchangePort : IPadThingsPort
{
    /// <summary>Another number after each opening of the window, also on another holder.</summary>
    int Opening { get; }
    /// <summary>The name of the one or the thing whose side stands at the left.</summary>
    string Partner { get; }
    /// <summary>The hero's companions in their order; empty where the window shows none of them.</summary>
    IReadOnlyList<PadExchangeCompanion> Companions { get; }
    /// <summary>What the move of a thing to the other side would meet; null when its facts do not read.</summary>
    AreaExchangeForecast? Forecast(string item, bool take);
    /// <summary>The places on the hero's body their thing can be worn on.</summary>
    IReadOnlyList<EquipmentSlot> WearSlots(string item);
    /// <param name="words">What the player is told of it, from what the window shows afterwards and what the game answered, when a question how many is answered. A message of the game about it comes first.</param>
    void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null);
    /// <summary>Goes to the next companion who opens, or the one before.</summary>
    void Turn(bool next);
    void Leave();
}

/// <summary>
/// The exchange screen: at the left the things of the other as a list, in the middle the thing in focus and whether it can go, at the right the hero's bag as <see cref="PadBagPage"/> draws it, with the place where the
/// thing would lie. LT and RT, or left and right, change the side; each side keeps its focus. A moves a thing at once, gold and ammunition ask how many where the game asks. What can go, and why not, the game says
/// (<see cref="AreaExchangeForecast"/>); no rule is here. Trade is the same screen with prices (<see cref="PadTradePage"/>).
/// </summary>
/// <param name="companions">The page of a companion's belongings: LB and RB go to the next one, nothing is taken all at once. Otherwise the page of a search, or of a look into a container, which moves nothing.</param>
/// <param name="layers">The layers the page is one of.</param>
/// <param name="layer">The layer of a page that is neither of the two.</param>
public class PadExchangePage(IPadExchangePort exchange, PadPageFrame frame, bool companions, Func<IPadLayers> layers, PadLayer? layer = null) : IPadPage
{
    public const string Main = "main", More = "more", TakeAll = "take all", Theirs = "their side", Mine = "my side", Menu = "exchange menu", Room = "room", Answer = "answer";

    private const string OfTheirs = "theirs ", OfMine = "mine ", List = "theirs";
    private const double Left = 96, ListWidth = 510, Sign = 68, HeadTop = 54, HeadHeight = 56, Carried = 170;
    protected const double Text = 24;

    private static readonly PadBox Grid = PadBagPage.GridAt(1214);
    protected static readonly PadBox Panel = new(640, PadPageFrame.Top, 540, Grid.Height);

    private readonly PadWalk _walk = new();
    private readonly PadThingPanel _panel = new(exchange);
    private PadList? _list;
    private int? _opening;
    // The element with the focus as this layout sees it, the thing of the bag that had it last, and where that lay.
    private string? _now, _mine;
    private PadBox _last = Grid with { Width = 1, Height = 1 };

    protected IPadLayers Layers => layers();
    protected PadPageFrame Frame => frame;

    public PadLayer Layer { get; } = layer ?? new(companions ? PadPages.Belongings : PadPages.Of(InterfaceMode.Loot),
        [
            PadLayer.Row(Main, "Take", ControllerButtons.A), PadLayer.Row(More, "More", ControllerButtons.X), .. companions ? Array.Empty<PromptEntry>() : [PadLayer.Row(TakeAll, "Take all", ControllerButtons.Y)],
            PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), PadLayer.Row(Theirs, "Their side", PromptTrigger.Left), PadLayer.Row(Mine, "Your side", PromptTrigger.Right),
            .. companions ? [PadLayer.Row(PadPageFrame.Before, "Previous companion", ControllerButtons.LB), PadLayer.Row(PadPageFrame.After, "Next companion", ControllerButtons.RB)] : Array.Empty<PromptEntry>(),
        ])
    {
        CoversWorld = true, StopsWorld = true, Unnamed = [Theirs, Mine, PadPageFrame.Before, PadPageFrame.After],
    };

    public virtual bool Can(string action, string? focus) => exchange.View is { } view && action switch
    {
        Main => !view.Contents && ThingAt(view, focus) is { } item && WhyNot(item, IsMine(focus)) is null,
        More => Entries(focus).Count > 0,
        TakeAll => !view.Contents && view.Loot.Count > 0,
        PadPageFrame.Before or PadPageFrame.After => exchange.Companions.Count > 1,
        _ => true,
    };

    public string Word(PromptEntry row, string? focus) => row.Id == Main ? MoveWord(IsMine(focus)) : row.Text;

    protected virtual string MoveWord(bool mine) => !mine ? "Take" : companions ? "Give" : "Put in";

    public virtual void Do(string action, string? focus)
    {
        if (exchange.View is not { } view) return;
        switch (action)
        {
            case Main: Move(view, ThingAt(view, focus)!, IsMine(focus)); break;
            case More: Ask(_panel.NameOf(view, ThingAt(view, focus)!), focus); break;
            case TakeAll: TakeThemAll(view); break;
            case Theirs when IsMine(focus): layers().SetFocus(Layer.Id, ToTheirs(view)); break;
            case Mine when !IsMine(focus) && ToMine(view) is { } mine: layers().SetFocus(Layer.Id, mine); break;
            case PadPageFrame.Before or PadPageFrame.After: exchange.LookAway(); exchange.Turn(action == PadPageFrame.After); break;
        }
    }

    // A direction that is held stops at the end of the list and between the two sides.
    public bool Move(PadDirection direction, bool again)
    {
        if (!again || exchange.View is not { } view || layers().Held(Layer.Id) is not { } from) return false;
        if (IsMine(from)) return direction == PadDirection.Left && _walk[from, direction] is null;
        var at = RowOf(view, from);
        return direction == PadDirection.Right || direction == PadDirection.Up && at <= 0 || direction == PadDirection.Down && at == ListOf(view).Count - 1;
    }

    public virtual bool GoBack()
    {
        exchange.LookAway();
        exchange.Leave();
        return true;
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (exchange.View is not { } view) return [];
        var rows = ListOf(view).Select(line => RowFor(view, line)).ToArray();
        var things = view.Grid.Select(thing => (Thing: thing, Id: OfMine + thing.Entity, Box: BoxOf(thing.Slot, thing.Width, thing.Height))).ToArray();
        _walk.Lay([.. things.Select(thing => (thing.Id, thing.Box, 0))]);
        Settle(view);
        var their = _list!.Elements(rows);
        var (theirs, mine, item, isMine) = (ToTheirs(view), ToMine(view), ThingAt(view, _now), IsMine(_now));

        var elements = new List<PadElement>();
        foreach (var element in their)
            elements.Add(!element.TakesFocus ? element : element with
            {
                // The rows know their neighbours: the bag beside them reaches further down than a short list.
                Up = rows.Length == 0 ? element.Id : rows[(RowOf(view, element.Id) + rows.Length - 1) % rows.Length].Id, Down = rows.Length == 0 ? element.Id : rows[(RowOf(view, element.Id) + 1) % rows.Length].Id,
                Left = element.Id, Right = mine ?? element.Id,
            });
        elements.AddRange(Head(view, isMine));
        elements.Add(new("grid", PadElementKind.Grid, Grid) { Cells = (SessionHeroGrid.Columns, SessionHeroGrid.Rows) });
        var forecast = view.Contents ? null : ForecastOf(view, _now);
        // Under the things, faint and with a light border: nothing else lies there.
        if (!isMine && forecast?.Place is { } place) elements.Add(new(Room, PadElementKind.Thing, BoxOf(place.Slot, place.Width, place.Height)) { TakesFocus = false, Picture = item, Grey = true, Marked = true });
        foreach (var (thing, id, box) in things)
        {
            string Way(PadDirection direction, string? beyond = null) => _walk[id, direction] ?? beyond ?? id;
            elements.Add(new(id, PadElementKind.Thing, box, PadBagPage.CountOf(view, thing.Entity), PadThingPanel.Small)
            {
                TakesFocus = true, Picture = thing.Entity, Ink = thing.Broken ? PadPicture.Red : null, Marked = !isMine && id == _mine, Grey = !view.Contents && WhyNot(thing.Entity, mine: true) is not null,
                Up = Way(PadDirection.Up), Down = Way(PadDirection.Down), Left = Way(PadDirection.Left, theirs), Right = Way(PadDirection.Right),
            });
        }
        elements.Add(new("panel", PadElementKind.Panel, Panel));
        elements.AddRange(_panel.Carried(view, ratings: false).Take(4).Select((row, i) => new PadElement($"carried {i}", PadElementKind.Label, new(Panel.X + 24, Panel.Bottom - 104 + i * 24, Panel.Width - 48, 26), row, PadThingPanel.Small)));
        LookAt(item);
        if (item is null) { exchange.LookAway(); return elements; }
        var middle = Panel with { Height = Panel.Height - Carried };
        var terms = Terms(view, item, isMine, middle).ToArray();
        elements.AddRange(_panel.Details(view, item, isMine ? view.Pc.FirstOrDefault(line => line.Entity == item)?.WearSlots ?? [] : exchange.WearSlots(item),
            terms is [var top, ..] ? middle with { Height = top.Box.Y - middle.Y } : middle, terms.Length > 0 ? 0 : 90));
        elements.AddRange(terms);
        var (words, good) = view.Contents ? ("You only look: nothing can be moved", true) : Answers(item, isMine, forecast);
        if (words.Length > 0) elements.Add(new(Answer, PadElementKind.Label, new(Panel.X + 24, middle.Bottom, Panel.Width - 48, 62), words, Text) { Marked = true, Ink = good ? null : PadPicture.Red });
        return elements;
    }

    /// <summary>The thing in focus now, null for none; asked in each layout.</summary>
    protected virtual void LookAt(string? item) { }

    /// <summary>What stands between the lines of the thing and the answer, from the top down: its price and what the other says of it.</summary>
    /// <param name="room">Where the lines of the thing stand; what is given here ends at its lower edge.</param>
    protected virtual IEnumerable<PadElement> Terms(AreaInventoryView view, string item, bool mine, PadBox room) => [];

    /// <summary>Whether the thing can go, in a sentence; false: it cannot.</summary>
    protected virtual (string Words, bool Good) Answers(string item, bool mine, AreaExchangeForecast? forecast) => (AnswerOf(forecast, mine), forecast is { Goes: true });

    /// <summary>The things at the left, a pile with its count.</summary>
    protected virtual IReadOnlyList<AreaInventoryLine> ListOf(AreaInventoryView view) { ArgumentNullException.ThrowIfNull(view); return view.Loot; }

    /// <summary>Why a thing cannot go over, in a word or two; null when it can.</summary>
    protected virtual string? WhyNot(string item, bool mine) => exchange.Forecast(item, !mine) is { } forecast ? ShortWhy(forecast.Verdict) : "cannot go";

    /// <summary>What stands at the right edge of a row of theirs that can go.</summary>
    protected virtual string DetailOf(AreaInventoryView view, AreaInventoryLine line, string? refused) =>
        refused ?? (view.BodyDoll.Any(slot => slot.Entity == line.Entity) ? "worn" : PadThingPanel.Broken(view, line.Entity) ? "broken" : string.Empty);

    /// <summary>The title between the two sides, and what each of them is.</summary>
    protected virtual (string Title, string Theirs, string Mine) Names(AreaInventoryView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        return companions ? ("Belongings", "What your companion carries", "What you carry") : (view.Contents ? "Contents" : "Search", "What lies in it", "What you carry");
    }

    private static PadBox BoxOf(int slot, int width, int height) => PadBagPage.BoxOf(Grid, slot, width, height);

    protected static bool IsMine(string? id) => id is not null && id.StartsWith(OfMine, StringComparison.Ordinal);

    private int RowOf(AreaInventoryView view, string? id)
    {
        var list = ListOf(view);
        for (var i = 0; i < list.Count; i++) if (OfTheirs + list[i].Entity == id) return i;
        return -1;
    }

    protected string? ThingAt(AreaInventoryView view, string? id) => IsMine(id) ? view.Grid.FirstOrDefault(thing => OfMine + thing.Entity == id)?.Entity : RowOf(view, id) is >= 0 and var at ? ListOf(view)[at].Entity : null;

    private AreaExchangeForecast? ForecastOf(AreaInventoryView view, string? id) => ThingAt(view, id) is { } item ? exchange.Forecast(item, !IsMine(id)) : null;

    private string ToTheirs(AreaInventoryView view) => ListOf(view) is not [var first, ..] ? _list!.Nothing : RowOf(view, _list!.Chosen) >= 0 ? _list.Chosen! : OfTheirs + first.Entity;

    // The thing that had the focus, else the one nearest to where it lay.
    private string? ToMine(AreaInventoryView view) => ThingAt(view, _mine) is not null ? _mine
        : view.Grid.OrderBy(thing => Away(BoxOf(thing.Slot, thing.Width, thing.Height))).Select(thing => OfMine + thing.Entity).FirstOrDefault();

    private double Away(PadBox box) => Math.Pow(Math.Max(0, Math.Max(box.X - _last.CentreX, _last.CentreX - box.Right)), 2) + Math.Pow(Math.Max(0, Math.Max(box.Y - _last.CentreY, _last.CentreY - box.Bottom)), 2);

    // Each opening begins at the first of their things. A thing of the bag that went hands the focus to the nearest one, the last one to the other side.
    private void Settle(AreaInventoryView view)
    {
        _now = layers().Held(Layer.Id);
        if (_list is null || _opening != exchange.Opening)
        {
            (_opening, _mine, _last) = (exchange.Opening, null, Grid with { Width = 1, Height = 1 });
            _list = new(List, new(Left, PadPageFrame.Top, ListWidth, Grid.Height), Nothing, () => _now);
            Go(ToTheirs(view));
        }
        else if (IsMine(_now) && ThingAt(view, _now) is null) { _mine = null; Go(ToMine(view) ?? ToTheirs(view)); }
        if (IsMine(_now) && view.Grid.FirstOrDefault(thing => OfMine + thing.Entity == _now) is { } at) (_mine, _last) = (_now, BoxOf(at.Slot, at.Width, at.Height));

        void Go(string id) { _now = id; layers().SetFocus(Layer.Id, id); }
    }

    private PadListRow RowFor(AreaInventoryView view, AreaInventoryLine line)
    {
        var refused = view.Contents ? null : WhyNot(line.Entity, mine: false);
        var broken = PadThingPanel.Broken(view, line.Entity);
        return new(OfTheirs + line.Entity, _panel.NameOf(view, line.Entity) + (line.Units > 1 ? string.Create(CultureInfo.InvariantCulture, $", {line.Units}") : string.Empty))
        {
            Picture = line.Entity, Grey = refused is not null, Detail = DetailOf(view, line, refused), Ink = broken ? PadPicture.Red : null,
        };
    }

    protected virtual bool WearsOnEmptyPlace => companions;

    /// <summary>Their thing can be worn as it is taken.</summary>
    protected virtual bool WearsAtOnce => true;

    /// <summary>What stands at the left when nothing is there.</summary>
    protected virtual string Nothing => companions ? "Carries nothing" : "Nothing in it";

    protected string NameOf(AreaInventoryView view, string item) => _panel.NameOf(view, item);

    private static string? ShortWhy(SessionInsertVerdict verdict) => verdict switch
    {
        SessionInsertVerdict.Accepted => null, SessionInsertVerdict.TooHeavy => "too heavy", SessionInsertVerdict.NoRoom => "no room", _ => "refused",
    };

    // Every cell of the bag is taken. Else the free ones do not lie together as the thing needs them.
    private bool Full => exchange.View is not { } view || view.Grid.Sum(thing => thing.Width * thing.Height) >= SessionHeroGrid.Columns * SessionHeroGrid.Rows;

    private string AnswerOf(AreaExchangeForecast? forecast, bool mine) => forecast switch
    {
        null => "It cannot change hands",
        { Joins: true } => "It joins what you have",
        { Goes: true } => mine ? $"{exchange.Partner} can take it" : "There is room in your bag",
        { Verdict: SessionInsertVerdict.TooHeavy } => mine ? $"Too heavy for {exchange.Partner}" : "Too heavy: you cannot carry that much more",
        { Verdict: SessionInsertVerdict.NoRoom } => mine ? "No room there for it" : Full ? "No room in your bag" : "No free place in your bag is large enough",
        _ => mine ? "It is refused" : "You take nothing technological",
    };

    // The names of both sides with LT and RT, the title between them, and below them the companions or what the two sides are.
    private IEnumerable<PadElement> Head(AreaInventoryView view, bool mine)
    {
        const double gap = 6;
        PadElement Trigger(string id, double x, PromptTrigger trigger) => new(id, PadElementKind.Label, new(x, HeadTop, Sign, HeadHeight)) { Trigger = trigger };
        PadElement Name(string id, double x, double width, string text, bool open, PromptTrigger trigger) => new(id, PadElementKind.Entry, new(x, HeadTop, width, HeadHeight), text, 26) { TakesFocus = false, Centred = true, Marked = open, Tap = open ? null : new(Trigger: trigger) };
        var (title, theirs, yours) = Names(view);
        yield return Trigger("their sign", Left, PromptTrigger.Left);
        yield return Name("their name", Left + Sign + gap, ListWidth - Sign - gap, exchange.Partner, !mine, PromptTrigger.Left);
        yield return new("title", PadElementKind.Title, new(Panel.X, HeadTop, Panel.Width, HeadHeight), title, 34) { Centred = true };
        yield return Name("my name", Grid.X, Grid.Width - Sign - gap, "Your bag", mine, PromptTrigger.Right);
        yield return Trigger("my sign", Grid.Right - Sign, PromptTrigger.Right);
        if (exchange.Companions is { Count: > 1 } all)
        {
            var open = all.TakeWhile(one => one.Entity != view.Holder).Count();
            foreach (var element in frame.Names([.. all.Select(one => (one.Name, !one.Opens))], open)) yield return element;
            yield break;
        }
        yield return new("their side", PadElementKind.Label, new(Left, PadPageFrame.PartsTop, ListWidth, HeadHeight), theirs, Text);
        yield return new("my side", PadElementKind.Label, new(Grid.X, PadPageFrame.PartsTop, Grid.Width, HeadHeight), yours, Text);
    }

    /// <summary>The thing goes to the other side.</summary>
    protected virtual void Move(AreaInventoryView before, string item, bool mine)
    {
        var (name, type) = (_panel.NameOf(before, item), exchange.TypeOf(item));
        exchange.Order(mine ? PadExchangeOrder.Give : PadExchangeOrder.Take, item, (after, answers) => PadExchangeWords.Moved(before, after, answers, item, name, type, mine, companions ? exchange.Partner : null));
    }

    private void TakeThemAll(AreaInventoryView before) => exchange.Order(PadExchangeOrder.TakeAll, string.Empty, (after, _) =>
    {
        string[] left = [.. after.Loot.Select(line => _panel.NameOf(after, line.Entity))];
        var taken = before.Loot.Count - left.Length;
        const int named = 3;
        return left.Length == 0 ? "You took everything"
            : $"{(taken == 0 ? "You took nothing" : string.Create(CultureInfo.InvariantCulture, $"You took {taken}"))}. Left there: {string.Join(", ", left.Take(named))}{(left.Length > named ? string.Create(CultureInfo.InvariantCulture, $" and {left.Length - named} more") : string.Empty)}";
    });

    private void Ask(string title, string? focus)
    {
        layers().Open(new PadShortListPage(Menu, title, () => Entries(focus), layers()));
        if (Entries(focus) is [var first, ..]) layers().SetFocus(Menu, first.Row.Id);
    }

    /// <summary>What can be done with their thing besides, for its menu.</summary>
    protected virtual IEnumerable<PadShortListEntry> Besides(string item) => [];

    // The menu of a thing: what A does, wearing their thing at once, and the order of the hero's bag.
    private IReadOnlyList<PadShortListEntry> Entries(string? id)
    {
        if (exchange.View is not { Contents: false } view || ThingAt(view, id) is not { } item) return [];
        var (entries, mine) = (new List<PadShortListEntry>(), IsMine(id));
        var why = WhyNot(item, mine) ?? string.Empty;
        void Add(string name, string detail, bool grey, Action act) => entries.Add(new(new("do " + name, name) { Detail = detail, Grey = grey }, act));
        Add(MoveWord(mine), why, why.Length > 0, () => Move(view, item, mine));
        if (mine) { Add("Put your bag in order", string.Empty, false, () => exchange.Order(PadExchangeOrder.Arrange, string.Empty, (_, answers) => PadExchangeWords.Arranged(answers))); return entries; }
        entries.AddRange(Besides(item));
        var slots = WearsAtOnce ? exchange.WearSlots(item) : [];
        foreach (var slot in slots)
        {
            var there = view.Doll.FirstOrDefault(worn => worn.Slot == slot)?.Entity;
            // The window of trade, a companion's too, wears a thing on an empty place alone.
            var taken = WearsOnEmptyPlace && there is not null;
            Add(slots.Count == 1 ? "Wear at once" : "Wear at once: " + PadBagPage.PlaceName(slot), why.Length > 0 ? why : there is null ? string.Empty : (taken ? "taken by " : "for ") + _panel.NameOf(view, there), why.Length > 0 || taken,
                () => exchange.Order(PadExchangeOrder.Wear, item, (after, answers) => PadExchangeWords.Worn(after, answers, item, _panel.NameOf(view, item)), slot));
        }
        return entries;
    }
}
