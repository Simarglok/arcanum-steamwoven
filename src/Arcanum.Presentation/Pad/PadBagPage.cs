using System.Globalization;
using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the pad orders for a thing of the bag. Each is a request the bag's own window makes.</summary>
public enum PadBagOrder
{
    Wear, TakeOff,
    /// <summary>The use of a thing on the hero, as by the right button.</summary>
    Use,
    /// <summary>The use of a thing that asks for its target, as by the window's sign of use.</summary>
    Aim,
    /// <summary>The thing is taken in hand to be thrown, as by the window's sign of use. The page closes and the choice of a target opens.</summary>
    Throw,
    Read, PickLock, Repair,
    /// <summary>Gives the thing to the spell or the item that waits for one.</summary>
    Choose,
    /// <summary>The thing is taken up to be moved. Nothing changes yet.</summary>
    Lift,
    /// <summary>The thing in hand goes to a cell of the bag.</summary>
    Move,
    /// <summary>The thing in hand stays where it was.</summary>
    PutBack,
    Drop,
    /// <summary>The bag is put in order; it names no thing.</summary>
    Arrange,
}

/// <summary>The orders that are a release of the mouse in the bag's own window.</summary>
public static class PadBagReleases
{
    /// <summary>The release the mouse would make; null for an order that is none.</summary>
    /// <param name="slot">The place on the body: where the thing goes for <see cref="PadBagOrder.Wear"/>, else where it is worn.</param>
    /// <param name="cell">The upper left cell a moved thing goes to.</param>
    public static AreaInventoryDrop? Of(PadBagOrder order, string item, EquipmentSlot? slot, int? cell) => order switch
    {
        PadBagOrder.Wear => new(AreaInventoryDropKind.Wear, new(item, null, 0), Slot: slot),
        PadBagOrder.TakeOff => new(AreaInventoryDropKind.TakeOffTo, new(item, slot, 0)),
        PadBagOrder.Aim or PadBagOrder.Throw => new(AreaInventoryDropKind.UseIcon, new(item, slot, 0)),
        PadBagOrder.Move => new(AreaInventoryDropKind.GridMove, new(item, null, 0), GridSlot: cell),
        PadBagOrder.PutBack => new(AreaInventoryDropKind.PutBack, new(item, slot, 0)),
        PadBagOrder.Drop => new(AreaInventoryDropKind.DropToGround, new(item, slot, 0)),
        _ => null,
    };
}

/// <summary>What the page of the bag asks of the game and orders it.</summary>
public interface IPadBagPort : IPadThingsPort
{
    AreaItemUseFacts? UseFacts(string item);
    /// <summary>What a repair with the skill would do; null when nothing is told ahead.</summary>
    SessionRepairForecast? RepairForecast(string item);
    /// <summary>What a throw would take of the hero's turn; the default outside a round.</summary>
    PadTurnFromHere Throw { get; }
    /// <summary>What it would take of the hero's turn to give this thing to the spell or the item that waits; the default outside a round.</summary>
    PadTurnFromHere Giving(string item);
    /// <summary>The spell or the item that waits for a thing takes this one.</summary>
    bool Fits(string item);
    /// <param name="words">What the player is told, from what the window shows after the act and what the session answered; without it the line the act wrote stands there.</param>
    void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null, Func<AreaInventoryView, AreaMoveAnswers, string>? words = null);
    /// <summary>Drops the choice of a thing.</summary>
    void CancelChoice();
}

/// <summary>
/// The bag: at the left the body with its nine places, in the middle the cells of the original's window with the same things in the same places, at the right what the game says of the thing in focus
/// and of what is worn where it would go. The focus goes from thing to thing by where they lie (<see cref="PadWalk"/>). LT and RT choose a filter: what does not fit is dim and passed over, nothing
/// leaves its place. No place, name, refusal or use is decided here. The left stick pushed in for <see cref="PadLayer.LongHold"/> puts the bag in order; what is used up is used by A held, Y held frees the quick button
/// on which a thing of the same kind lies, and View held is the menu of the thing.
/// </summary>
/// <param name="choice">The page while a spell or an item waits for a thing: only what fits is lit, A gives it, B drops the choice.</param>
/// <param name="layers">The layers the page is one of.</param>
/// <param name="put">Lays a thing on one of the ten buttons; null where that is not asked.</param>
public sealed class PadBagPage(IPadBagPort bag, PadPageFrame frame, bool choice, Func<IPadLayers> layers, PadPutPage? put = null) : IPadPage
{
    public const string Main = "main", More = "more", Take = "take up", ToButton = "to a button", Sort = "sort", SortRow = "sort row", ShowAll = "show all", Menu = "bag menu", SortWord = "put in order", ThrowWord = "Throw",
        Spend = "use up", Throws = "throw it", Free = "free the button", OfBody = "body";
    // The body is laid on cells of the bag, as the original's window lays it (0x5CAC58); a worn thing is drawn at its own size there, so many units for one of its pixels.
    private const double Left = 96, Cell = 61, GridLeft = 730, PanelLeft = 1364, PointsLeft = 1214, PanelWidth = 460, Text = 24, OwnSize = Cell / 32;
    private const int BodyColumns = 10, BodyRows = 7, FeetColumn = 3, FeetWide = 4, FeetHigh = 3;
    internal const double Small = PadThingPanel.Small;
    private const string InBag = "bag ", OnBody = "worn ";

    private static readonly PadBox Grid = new(GridLeft, PadPageFrame.Top, Cell * SessionHeroGrid.Columns, Cell * SessionHeroGrid.Rows), Panel = new(PanelLeft, PadPageFrame.Top, PanelWidth, Cell * SessionHeroGrid.Rows),
        OnCells = new(Left, PadPageFrame.Top, BodyColumns * Cell, BodyRows * Cell), FeetCells = new(Left + FeetColumn * Cell, PadPageFrame.Top + BodyRows * Cell, FeetWide * Cell, FeetHigh * Cell);
    /// <summary>Where the page says something of the thing in hand: at the foot of the panel.</summary>
    internal static readonly PadBox FootLine = new(PanelLeft + PadThingPanel.Side, Panel.Bottom - PadThingPanel.Foot - 68, PanelWidth - 2 * PadThingPanel.Side, 68);

    // The nine places as they stand on a body.
    private static readonly (EquipmentSlot Slot, string Name, int Column, int Row, int Wide, int High)[] Body =
    [
        (EquipmentSlot.Helmet, "Head", 4, 0, 2, 2), (EquipmentSlot.Medallion, "Neck", 7, 1, 2, 1), (EquipmentSlot.Weapon, "Weapon", 0, 2, 3, 4), (EquipmentSlot.Armor, "Armour", 3, 2, 4, 5), (EquipmentSlot.Shield, "Shield", 7, 2, 3, 4),
        (EquipmentSlot.Ring1, "Ring", 7, 0, 1, 1), (EquipmentSlot.Gauntlets, "Hands", 1, 0, 2, 2), (EquipmentSlot.Ring2, "Second ring", 8, 0, 1, 1), (EquipmentSlot.Boots, "Feet", 4, 8, 2, 2),
    ];

    private static readonly (string Name, SessionItemType[] Types)[] Filters =
    [
        ("All", Enum.GetValues<SessionItemType>()), ("Arms", [SessionItemType.Weapon, SessionItemType.Ammo]), ("Clothes", [SessionItemType.Armor]), ("Potions, food", [SessionItemType.Food]),
        ("Papers", [SessionItemType.Scroll, SessionItemType.Written]), ("Other", [SessionItemType.Generic, SessionItemType.Key, SessionItemType.KeyRing, SessionItemType.Gold]),
    ];

    private readonly PadWalk _walk = new();
    private readonly PadThingPanel _panel = new(bag);
    private int _filter;
    // Where the focus was in the bag last, whether it belongs there, and the place on the body the page itself gave it while nothing in the bag was lit.
    private PadBox _last = Grid with { Width = Cell, Height = Cell };
    private bool _inBag = true;
    private string? _given;
    // The thing in hand: its own cells are shown empty.
    private string? _lifted;

    public PadLayer Layer { get; } = choice
        ? new(PadPages.BagChoice, PadLayer.Row(Main, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Cancel", ControllerButtons.B)) { CoversWorld = true, StopsWorld = true }
        : PadPageFrame.Layer(PadTab.Inventory, parts: true, PadLayer.Row(SortRow, SortWord, ControllerButtons.L3, Sort, SortWord) with { HeldAfter = PadLayer.LongHold, HeldToggles = true, FingerHolds = true, Leads = true },
            Held("spend row", ControllerButtons.A, Spend, "use"), Held("throw row", ControllerButtons.A, Throws, "throw"), PadLayer.Row(Main, "Use", ControllerButtons.A), PadLayer.Row(More, "More", ControllerButtons.X),
            PadLayer.Row(ToButton, "To a button", ControllerButtons.Y, Free, "free it") with { HeldAfter = PadLayer.LongHold }, PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), PadLayer.Row(Take, "Move", ControllerButtons.R3), Held("more row", ControllerButtons.View, More, "more"));

    // A row that has only its held action.
    private static PromptEntry Held(string id, ControllerButtons button, string action, string word) => PadLayer.Row(id, word, button, action, word) with { HeldToggles = button == ControllerButtons.A, FingerHolds = true };

    private string? Now => layers().Held(Layer.Id);

    public bool Can(string action, string? focus) => bag.View is { } view && action switch
    {
        Main => MainOf(view, focus) is not null && SpentBy(view, focus) is null, Spend or Throws => SpentBy(view, focus) == action, Free => KindOn(view, focus) is not null, More => Entries(focus).Count > 0, Take => InGrid(view, focus) is not null, ToButton => put is not null && ThingAt(view, focus) is not null,
        SortRow or "spend row" or "throw row" or "more row" => false, _ => true,
    };

    // What is used up by it is used by A held alone: the held action, null for everything else. Lockpicks, a camera and what is worn or read stay.
    private string? SpentBy(AreaInventoryView view, string? focus) => !choice && InGrid(view, focus) is { } thing && MainOf(view, focus)?.Word is { } word && bag.UseFacts(thing.Entity) is { } facts
        ? word == ThrowWord ? Throws : word == "Use" && (facts.HealingKit || facts.Type is AreaItemUseFacts.FoodType or AreaItemUseFacts.ScrollType) ? Spend : null : null;

    private int? KindOn(AreaInventoryView view, string? focus) => InGrid(view, focus) is { } thing ? put?.KindOn(thing.Entity) : null;

    public void OnTop() => _lifted = null;

    public string Word(PromptEntry row, string? focus) => row.Id == Main && bag.View is { } view && MainOf(view, focus) is { } main ? main.Word : row.Text;

    public void Do(string action, string? focus)
    {
        if (bag.View is not { } view) return;
        // The words of the thing go before the page does; what the frame tells of the next page comes after.
        if (PadPageFrame.Leads(action)) bag.LookAway();
        if (!choice && frame.Do(action)) return;
        switch (action)
        {
            case Main or Spend or Throws: MainOf(view, focus)?.Do(); break;
            case Free: put!.Free(KindOn(view, focus)!.Value); break;
            case More: Ask(_panel.NameOf(view, ThingAt(view, focus)!), () => Entries(focus)); break;
            case ToButton: put!.Open(HotkeyEntry.ForItem(ThingAt(view, focus)!)); break;
            case Take: TakeUp(InGrid(view, focus)!); break;
            case Sort: Arrange(); break;
            // A finger on what the filter passes over.
            case ShowAll: _filter = 0; layers().SetFocus(Layer.Id, focus!); break;
            case PadPageFrame.PartBefore or PadPageFrame.PartAfter: _filter = (_filter + (action == PadPageFrame.PartAfter ? 1 : Filters.Length - 1)) % Filters.Length; break;
        }
    }

    // A direction that is held stops between the bag and the body.
    public bool Move(PadDirection direction, bool again) => again && Now is { } from && _walk[from, direction] is { } to && from.StartsWith(InBag, StringComparison.Ordinal) != to.StartsWith(InBag, StringComparison.Ordinal);

    public bool GoBack()
    {
        bag.LookAway();
        if (choice) bag.CancelChoice(); else frame.Leave();
        return true;
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (bag.View is not { } view) return [];
        var things = view.Grid.Select(thing => (Thing: thing, Id: InBag + thing.Entity, Lit: Lit(thing.Entity, _filter), Box: BoxOf(thing))).ToArray();
        var places = Body.Select(place => (place.Slot, Id: OnBody + place.Slot, Box: OnBodyCells(place.Column, place.Row, place.Wide, place.High),
            Worn: view.Doll.FirstOrDefault(slot => slot.Slot == place.Slot)?.Entity)).ToArray();
        bool Takes(string? worn) => !choice || worn is not null && bag.Fits(worn);
        var ways = things.Where(thing => thing.Lit).Select(thing => (thing.Id, thing.Box, Field: 0)).Concat(places.Where(place => Takes(place.Worn)).Select(place => (place.Id, place.Box, Field: 1))).ToArray();
        _walk.Lay(ways);
        Settle(ways);
        // A direction in which nothing lies names the element itself, so the focus stays.
        string Way(string id, PadDirection direction) => _walk[id, direction] ?? id;
        PadElement Walked(PadElement element) => element with { Up = Way(element.Id, PadDirection.Up), Down = Way(element.Id, PadDirection.Down), Left = Way(element.Id, PadDirection.Left), Right = Way(element.Id, PadDirection.Right) };

        var elements = new List<PadElement>(Head(view)) { new("grid", PadElementKind.Grid, Grid) { Cells = (SessionHeroGrid.Columns, SessionHeroGrid.Rows) },
            new("body", PadElementKind.Grid, OnCells) { Cells = (BodyColumns, BodyRows), Role = OfBody }, new("feet", PadElementKind.Grid, FeetCells) { Cells = (FeetWide, FeetHigh), Role = OfBody } };
        foreach (var (thing, id, lit, box) in things)
        {
            // Its own cells are empty while it is in hand.
            if (thing.Entity == _lifted) { elements.Add(Walked(new(id, PadElementKind.Grid, box) { TakesFocus = true, Cells = (thing.Width, thing.Height) })); continue; }
            var key = choice ? null : put?.KindOn(thing.Entity);
            elements.Add(Walked(new(id, PadElementKind.Thing, box, CountOf(view, thing.Entity), Small)
            {
                TakesFocus = lit, Grey = !lit, Tap = lit || choice ? null : new(Action: ShowAll), Picture = thing.Entity, Ink = thing.Broken ? PadPicture.Red : null,
                Button = key is { } place ? PadSlots.ThumbOf(place).Button : ControllerButtons.None, Trigger = key >= PadSlots.Near ? PromptTrigger.Left : PromptTrigger.None,
            }));
        }
        foreach (var (slot, id, box, worn) in places)
            elements.Add(Walked(new(id, PadElementKind.Thing, box) { Picture = worn is null ? PadThingNames.Place(slot) : PadThingNames.Worn(worn), Natural = OwnSize, Faint = worn is null, TakesFocus = Takes(worn), Grey = !Takes(worn) }));
        if (choice && ThingAt(view, Now) is { } meant) elements.AddRange(Points(bag.Giving(meant)));
        if (choice && ways.Length == 0) elements.Add(new("nothing", PadElementKind.Entry, new(Panel.X + PadThingPanel.Side, Panel.Y + 24, Panel.Width - 2 * PadThingPanel.Side, 58), "Nothing here will do", Text) { Grey = true });
        elements.AddRange(Carried(view));
        elements.Add(new("panel", PadElementKind.Panel, Panel));
        var foot = _lifted is null && view.Unplaced.Count > 0 ? "No room in the bag: " + string.Join(", ", view.Unplaced) : string.Empty;
        if (foot.Length > 0) elements.Add(new("unplaced", PadElementKind.Label, FootLine, foot, Text) { Ink = PadPicture.Red });
        if (ThingAt(view, Now) is { } open)
        {
            var worn = WornAt(view, Now)?.Slot;
            elements.AddRange(_panel.Details(view, open, worn is null ? view.Pc.FirstOrDefault(line => line.Entity == open)?.WearSlots ?? [] : [], Panel, _lifted is not null || foot.Length > 0 ? Panel.Bottom - FootLine.Y + 14 : 0,
                worn is { } on ? "worn: " + PlaceName(on).ToLowerInvariant() : string.Empty));
            return elements;
        }
        bag.LookAway();
        if (places.FirstOrDefault(place => place.Id == Now) is { Id: not null } empty && ways.Length > 0) elements.AddRange(PadThingPanel.Nothing(PlaceName(empty.Slot), Panel));
        return elements;
    }

    private static PadBox OnBodyCells(int column, int row, int wide, int high) => new(Left + column * Cell + 1, PadPageFrame.Top + row * Cell + 1, wide * Cell - 2, high * Cell - 2);

    internal static PadBox BoxOf(AreaGridItem thing) => BoxOf(Grid, thing.Slot, thing.Width, thing.Height);

    internal static PadBox BoxOf(int slot, int width, int height) => BoxOf(Grid, slot, width, height);

    /// <summary>Where a thing lies in a bag drawn with this page's cells.</summary>
    internal static PadBox BoxOf(PadBox grid, int slot, int width, int height) =>
        new(grid.X + slot % SessionHeroGrid.Columns * Cell + 1, grid.Y + slot / SessionHeroGrid.Columns * Cell + 1, width * Cell - 2, height * Cell - 2);

    /// <summary>The cells of a bag, as large as here, from another left edge.</summary>
    internal static PadBox GridAt(double left) => Grid with { X = left };

    /// <summary>The name of a place on the body.</summary>
    internal static string PlaceName(EquipmentSlot slot) => Body.First(place => place.Slot == slot).Name;

    private bool Lit(string item, int filter) => choice ? bag.Fits(item)
        : filter == 0 || Filters[filter].Types.Contains(item == SessionHeroGrid.GoldEntity ? SessionItemType.Gold : bag.TypeOf(item) ?? SessionItemType.Generic);

    internal static string CountOf(AreaInventoryView view, string item)
    {
        var count = item == SessionHeroGrid.GoldEntity ? view.Gold : view.Pc.FirstOrDefault(line => line.Entity == item)?.Units ?? 0;
        return count > 0 ? count.ToString(CultureInfo.InvariantCulture) : string.Empty;
    }

    private static string? ThingAt(AreaInventoryView view, string? id) => id is null ? null
        : id.StartsWith(InBag, StringComparison.Ordinal) ? view.Grid.FirstOrDefault(thing => thing.Entity == id[InBag.Length..])?.Entity : WornAt(view, id)?.Entity;

    private static AreaGridItem? InGrid(AreaInventoryView view, string? id) => id is not null && id.StartsWith(InBag, StringComparison.Ordinal) ? view.Grid.FirstOrDefault(thing => thing.Entity == id[InBag.Length..]) : null;

    private void TakeUp(AreaGridItem thing)
    {
        _lifted = thing.Entity;
        bag.Order(PadBagOrder.Lift, thing.Entity);
        layers().Open(new PadBagMovePage(bag, thing, _panel.NameOf(bag.View!, thing.Entity), layers()));
    }

    private static AreaDollSlot? WornAt(AreaInventoryView view, string? id) => id is not null && id.StartsWith(OnBody, StringComparison.Ordinal) ? view.Doll.FirstOrDefault(slot => OnBody + slot.Slot == id && slot.Entity is not null) : null;

    // The focus stays in the bag: a thing that went or is passed over now hands it to the nearest one. While none is lit a place of the body has it.
    private void Settle((string Id, PadBox Box, int Field)[] ways)
    {
        var now = Now;
        var at = Array.FindIndex(ways, way => way.Id == now);
        if (at >= 0 && now!.StartsWith(InBag, StringComparison.Ordinal)) { (_inBag, _last, _given) = (true, ways[at].Box, null); return; }
        if (at >= 0 && now != _given) { (_inBag, _given) = (false, null); return; }
        if (!_inBag && at < 0 && now is not null) _inBag = true;
        if (!_inBag) return;
        var near = ways.Where(way => way.Id.StartsWith(InBag, StringComparison.Ordinal)).OrderBy(way => Away(way.Box)).Select(way => way.Id).FirstOrDefault();
        if (near is not null) layers().SetFocus(Layer.Id, near);
        else if (ways.Length > 0 && at < 0) layers().SetFocus(Layer.Id, _given = ways.Any(way => way.Id == OnBody + EquipmentSlot.Weapon) ? OnBody + EquipmentSlot.Weapon : ways[0].Id);

        double Away(PadBox box) => Math.Pow(Math.Max(0, Math.Max(box.X - _last.CentreX, _last.CentreX - box.Right)), 2) + Math.Pow(Math.Max(0, Math.Max(box.Y - _last.CentreY, _last.CentreY - box.Bottom)), 2);
    }

    private IEnumerable<PadElement> Head(AreaInventoryView view) => choice
        ? [new("which", PadElementKind.Title, new(Left, 96, PointsLeft - Left - 24, 56), "Choose a thing", 34)]
        : frame.Elements(PadTab.Inventory, [.. Filters.Select((filter, i) => $"{filter.Name} {view.Grid.Count(thing => Lit(thing.Entity, i))}")], _filter);

    // Over the details of the thing, in the words of the choice over the world.
    private static IEnumerable<PadElement> Points(PadTurnFromHere turn) => turn is not { InRound: true, Plan: { } plan } ? []
        : PadTurnWords.Warned(plan).Select((line, i) => new PadElement($"points {i}", PadElementKind.Label, new(PointsLeft, 84 + i * 40, Panel.Right - PointsLeft, 36), line.Text, Text) { Detail = line.Detail });

    // The two sums of what is worn beside the feet, and under them two lines of fields with the same space above each; the lower one ends with the cells and the panel.
    private IEnumerable<PadElement> Carried(AreaInventoryView view)
    {
        const double wide = 167, high = 150, field = 44;
        foreach (var (id, x, word, value) in view.HeroRatings is { } both ? new[] { ("damage", Left, "Damage", both.Damage), ("armour", OnCells.Right - wide, "Armour", both.Armour) } : [])
        {
            var box = new PadBox(x, 651, wide, high);
            yield return new("box " + id, PadElementKind.Label, box) { Role = "box" };
            yield return new("word " + id, PadElementKind.Label, new(x + 10, box.Y + 24, wide - 20, 36), word, Text) { Centred = true, Ink = PadPicture.Dim };
            yield return new(id, PadElementKind.Label, new(x + 10, box.Y + 72, wide - 20, 52), value.ToString(CultureInfo.InvariantCulture), 38) { Centred = true, Strong = true };
        }
        var gap = (Grid.Bottom - FeetCells.Bottom - 2 * field) / 2;
        var line = new PadBox(Left, FeetCells.Bottom + gap, OnCells.Width, field);
        foreach (var sum in PadSums.Fields(view, line, Text, 40, bag.Measure)) yield return sum;
        foreach (var said in PadSums.Load(view, bag.Texts, line with { Y = line.Bottom + gap }, Text, bag.Measure)) yield return said;
    }

    private void Arrange() => bag.Order(PadBagOrder.Arrange, string.Empty, words: (_, answers) => PadExchangeWords.Arranged(answers));

    // The names are those of before the act: a thing that went away has none here.
    private void Wear(AreaInventoryView before, string item, EquipmentSlot slot)
    {
        var (name, old) = (_panel.NameOf(before, item), before.Doll.FirstOrDefault(place => place.Slot == slot)?.Entity is { } worn ? _panel.NameOf(before, worn) : string.Empty);
        bag.Order(PadBagOrder.Wear, item, slot, words: (after, answers) => PadExchangeWords.Dressed(before, after, answers, item, name, slot, old));
    }

    private void TakeOff(AreaInventoryView before, string item, EquipmentSlot slot)
    {
        var name = _panel.NameOf(before, item);
        bag.Order(PadBagOrder.TakeOff, item, slot, words: (after, answers) => PadExchangeWords.TookOff(after, answers, item, name));
    }

    private void Drop(AreaInventoryView before, string item, EquipmentSlot? slot)
    {
        var name = _panel.NameOf(before, item);
        bag.Order(PadBagOrder.Drop, item, slot, words: (after, answers) => PadExchangeWords.Dropped(before, after, answers, item, name));
    }

    private void Repair(AreaInventoryView before, string item)
    {
        var name = _panel.NameOf(before, item);
        bag.Order(PadBagOrder.Repair, item, words: (_, answers) => PadExchangeWords.Repaired(answers, name));
    }

    private void Use(AreaInventoryView before, PadBagOrder order, string item)
    {
        var name = _panel.NameOf(before, item);
        bag.Order(order, item, words: (_, answers) => order == PadBagOrder.Choose ? PadUseWords.Chosen(answers, name) : PadUseWords.Of(answers, name, order == PadBagOrder.Read));
    }

    // What A does with the thing at an element, and its word; null when the game has no one act for it.
    private (string Word, Action Do)? MainOf(AreaInventoryView view, string? id)
    {
        if (ThingAt(view, id) is not { } item) return null;
        if (choice) return ("Choose", () => Use(view, PadBagOrder.Choose, item));
        if (WornAt(view, id) is { } worn) return ("Take off", () => TakeOff(view, item, worn.Slot));
        if (view.Pc.FirstOrDefault(line => line.Entity == item) is not { } thing) return null;
        if (thing.WearSlots is [var only]) return ("Wear", () => Wear(view, item, only));
        if (thing.WearSlots.Count > 1) return ("Wear", () => AskHand(item));
        if (thing.Written) return ("Read", () => Use(view, PadBagOrder.Read, item));
        return thing.Lockpick ? ("Use lockpicks", () => Use(view, PadBagOrder.PickLock, item)) : UseOf(view, item);
    }

    // Nearly every use in the game asks for a target. Food and what heals go to the hero at once, as by the right button; a scroll or a device could harm him, so it asks.
    // A thing whose use is a throw is thrown.
    private (string Word, Action Do)? UseOf(AreaInventoryView view, string item) => bag.UseFacts(item) is not { CanUseBox: true } facts ? null
        : facts.UseIsThrow ? (ThrowWord, () => Throw(view, item)) : ("Use", () => Use(view, Asks(facts) ? PadBagOrder.Aim : PadBagOrder.Use, item));

    // The game would take the turn of a hero who cannot pay for the throw, so it is not begun.
    private void Throw(AreaInventoryView before, string item)
    {
        var name = _panel.NameOf(before, item);
        if (bag.Throw.Refusal is { } why) { frame.Tell($"You cannot throw {name}: {why}"); return; }
        // What was told of the last act does not go along to the choice of a target.
        frame.Tell(string.Empty);
        bag.Order(PadBagOrder.Throw, item, words: (_, _) => PadUseWords.NotThrown(name));
    }

    private static bool Asks(AreaItemUseFacts facts) => facts.Wearable || facts.NeedsTarget && facts is not ({ Type: AreaItemUseFacts.FoodType } or { HealingKit: true });

    // The list begins at its first entry each time, not where it was left: that could be Drop.
    private void Ask(string title, Func<IReadOnlyList<PadShortListEntry>> choices)
    {
        layers().Open(new PadShortListPage(Menu, title, choices, layers()));
        if (choices() is [var first, ..]) layers().SetFocus(Menu, first.Row.Id);
    }

    private void AskHand(string item) => Ask("On which hand?", () => bag.View is not { } view || view.Pc.FirstOrDefault(line => line.Entity == item) is not { } ring ? []
        : [.. ring.WearSlots.Select(slot => new PadShortListEntry(new("hand " + slot, PlaceName(slot))
        {
            Detail = view.Doll.FirstOrDefault(worn => worn.Slot == slot)?.Entity is { } there ? _panel.NameOf(view, there) : "nothing there",
        }, () => Wear(view, item, slot)))]);

    // The menu of a thing: what A does and the rest the game can do with it here.
    private IReadOnlyList<PadShortListEntry> Entries(string? id)
    {
        if (bag.View is not { } view || ThingAt(view, id) is not { } item) return [];
        var entries = new List<PadShortListEntry>();
        void Add(string name, string detail, bool grey, Action act) => entries.Add(new(new("do " + name, name) { Detail = detail, Grey = grey }, act));
        void AddUse((string Word, Action Do) use)
        {
            var turn = use.Word == ThrowWord ? bag.Throw : default;
            Add(use.Word, turn.Refusal ?? turn.Takes, turn.Refusal is not null, use.Do);
        }
        if (MainOf(view, id) is { } main) AddUse(main);
        var facts = bag.UseFacts(item);
        // A worn thing or one to wear can have a use besides.
        if (facts is { Wearable: true } && UseOf(view, item) is { } use) AddUse(use);
        if (facts is { NeedsTarget: true, CanUseBox: true, Wearable: false, UseIsThrow: false, Lockpick: false })
        {
            var asks = Asks(facts);
            Add(asks ? "Use on yourself" : "Use on another", string.Empty, false, () => Use(view, asks ? PadBagOrder.Use : PadBagOrder.Aim, item));
        }
        if (view.Pc.FirstOrDefault(line => line.Entity == item) is { Repairable: true })
        {
            var forecast = bag.RepairForecast(item);
            Add("Repair", forecast is null ? string.Empty : RepairWords(forecast), forecast is { Cannot: not GameSessionFailure.None }, () => Repair(view, item));
        }
        if (InGrid(view, id) is { } placed) Add("Move in the bag", string.Empty, false, () => TakeUp(placed));
        if (put is not null)
        {
            var why = put.Refusal(HotkeyEntry.ForItem(item));
            Add(PadPutPage.Title, why?.Short ?? "as Y does", why is not null, () => put.Open(HotkeyEntry.ForItem(item)));
        }
        // How many of a pile, and whether the thing can be dropped at all, the game asks and tells itself.
        Add("Drop", string.Empty, false, () => Drop(view, item, WornAt(view, id)?.Slot));
        return entries;
    }

    private static string RepairWords(SessionRepairForecast forecast) => forecast.Cannot != GameSessionFailure.None ? AreaInventoryHost.Refusal(forecast.Cannot)
        : forecast.Status != ItemRepairStatus.Repaired ? "restores nothing"
        : string.Create(CultureInfo.InvariantCulture, $"mends {forecast.Mends}{(forecast.Loses > 0 ? $", loses {forecast.Loses} for good" : "")}{(forecast.TakesFate ? ", takes the fate point" : "")}");
}
