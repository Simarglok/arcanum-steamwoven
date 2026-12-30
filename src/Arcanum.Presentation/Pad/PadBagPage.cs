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
        PadBagOrder.Aim => new(AreaInventoryDropKind.UseIcon, new(item, slot, 0)),
        PadBagOrder.Move => new(AreaInventoryDropKind.GridMove, new(item, null, 0), GridSlot: cell),
        PadBagOrder.PutBack => new(AreaInventoryDropKind.PutBack, new(item, slot, 0)),
        PadBagOrder.Drop => new(AreaInventoryDropKind.DropToGround, new(item, slot, 0)),
        _ => null,
    };
}

/// <summary>What the page of the bag asks of the game and orders it.</summary>
public interface IPadBagPort
{
    /// <summary>What the hero's own bag shows; null while it is closed.</summary>
    AreaInventoryView? View { get; }
    /// <summary>The texts of the window's lines.</summary>
    AreaInventoryTexts Texts { get; }
    /// <summary>The kind of a thing; null when it is not known.</summary>
    SessionItemType? TypeOf(string item);
    /// <summary>What the game says of a thing; null when it says nothing.</summary>
    /// <param name="focused">The thing has the focus, which counts as the pointer at rest on it.</param>
    AreaItemDescription? Describe(string item, bool focused);
    /// <summary>The focus is on no thing.</summary>
    void LookAway();
    AreaItemUseFacts? UseFacts(string item);
    /// <summary>What a repair with the skill would do; null when nothing is told ahead.</summary>
    SessionRepairForecast? RepairForecast(string item);
    /// <summary>The spell or the item that waits for a thing takes this one.</summary>
    bool Fits(string item);
    void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null);
    /// <summary>Drops the choice of a thing.</summary>
    void CancelChoice();
}

/// <summary>
/// The bag: at the left the body with its nine places, in the middle the cells of the original's window with the same things in the same places, at the right what the game says of the thing in focus
/// and of what is worn where it would go. The focus goes from thing to thing by where they lie (<see cref="PadWalk"/>). LT and RT choose a filter: what does not fit is dim and passed over, nothing
/// leaves its place. No place, name, refusal or use is decided here. The button under the body puts the bag in order at one press, the left stick pushed in does so after <see cref="SortAfter"/>.
/// </summary>
/// <param name="choice">The page while a spell or an item waits for a thing: only what fits is lit, A gives it, B drops the choice.</param>
/// <param name="layers">The layers the page is one of.</param>
/// <param name="put">Lays a thing on one of the ten buttons; null where that is not asked.</param>
/// <param name="holds">Whether what is held has to be held; null: it has.</param>
public sealed class PadBagPage(IPadBagPort bag, PadPageFrame frame, bool choice, Func<IPadLayers> layers, PadPutPage? put = null, Func<PadHoldMode>? holds = null) : IPadPage
{
    public const string Main = "main", More = "more", Take = "take up", ToButton = "to a button", Sort = "sort", SortRow = "sort row", Menu = "bag menu", SortWord = "Put in order";
    /// <summary>The seconds the left stick is held until the bag is put in order (the owner, 2026-12-29).</summary>
    public const double SortAfter = 1.5;
    /// <summary>The row under the body, beside the lowest cells.</summary>
    public static readonly PadBox ButtonRow = new(Left, 888, 3 * PlacePitchX - PlaceGap, 58);

    private const double Left = 96, PlaceGap = 8, PlacePitchX = 158, PlacePitchY = 128, Cell = 61, GridLeft = 596, PanelLeft = 1240, Side = 24, Text = 24;
    internal const double Small = 22;
    private const string InBag = "bag ", OnBody = "worn ";

    private static readonly PadBox Grid = new(GridLeft, PadPageFrame.Top, Cell * SessionHeroGrid.Columns, Cell * SessionHeroGrid.Rows), Panel = new(PanelLeft, PadPageFrame.Top, 1824 - PanelLeft, Cell * SessionHeroGrid.Rows);

    // The nine places as they stand on a body.
    private static readonly (EquipmentSlot Slot, string Name, int Column, int Row)[] Body =
    [
        (EquipmentSlot.Helmet, "Head", 1, 0), (EquipmentSlot.Medallion, "Neck", 2, 0), (EquipmentSlot.Weapon, "Weapon", 0, 1), (EquipmentSlot.Armor, "Armour", 1, 1), (EquipmentSlot.Shield, "Shield", 2, 1),
        (EquipmentSlot.Ring1, "Ring", 0, 2), (EquipmentSlot.Gauntlets, "Hands", 1, 2), (EquipmentSlot.Ring2, "Second ring", 2, 2), (EquipmentSlot.Boots, "Feet", 1, 3),
    ];

    private static readonly (string Name, SessionItemType[] Types)[] Filters =
    [
        ("All", Enum.GetValues<SessionItemType>()), ("Arms", [SessionItemType.Weapon, SessionItemType.Ammo]), ("Clothes", [SessionItemType.Armor]), ("Potions, food", [SessionItemType.Food]),
        ("Papers", [SessionItemType.Scroll, SessionItemType.Written]), ("Other", [SessionItemType.Generic, SessionItemType.Key, SessionItemType.KeyRing, SessionItemType.Gold]),
    ];

    private readonly PadWalk _walk = new();
    private int _filter;
    // Where the focus was in the bag last, whether it belongs there, and the place on the body the page itself gave it while nothing in the bag was lit.
    private PadBox _last = Grid with { Width = Cell, Height = Cell };
    private bool _inBag = true;
    private string? _given;
    // The thing in hand: its own cells are shown empty.
    private string? _lifted;

    public PadLayer Layer { get; } = choice
        ? new(PadPages.BagChoice, PadLayer.Row(Main, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Cancel", ControllerButtons.B)) { CoversWorld = true, StopsWorld = true }
        : PadPageFrame.Layer(PadTab.Inventory, parts: true, PadLayer.Row(Main, "Use", ControllerButtons.A), PadLayer.Row(More, "More", ControllerButtons.X), PadLayer.Row(ToButton, "To a button", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
            PadLayer.Row(SortRow, SortWord, ControllerButtons.L3, Sort, SortWord) with { HeldAfter = SortAfter, HeldToggles = true, Quiet = true }, PadLayer.Row(Take, "Move", ControllerButtons.R3));

    private string? Held => layers().Held(Layer.Id);

    public bool Can(string action, string? focus) => bag.View is { } view && action switch { Main => MainOf(view, focus) is not null, More => Entries(focus).Count > 0, Take => InGrid(view, focus) is not null, ToButton => put is not null && ThingAt(view, focus) is not null, SortRow => false, _ => true };

    public void OnTop() => _lifted = null;

    public string Word(PromptEntry row, string? focus) => row.Id == Main && bag.View is { } view && MainOf(view, focus) is { } main ? main.Word : row.Text;

    public void Do(string action, string? focus)
    {
        if (bag.View is not { } view) return;
        // The words of the thing go before the page does; what the frame tells of the next page comes after.
        if (action is PadPageFrame.Before or PadPageFrame.After or PadPageFrame.Close) bag.LookAway();
        if (!choice && frame.Do(action)) return;
        switch (action)
        {
            case Main: MainOf(view, focus)?.Do(); break;
            case More: Ask(NameOf(view, ThingAt(view, focus)!), () => Entries(focus)); break;
            case ToButton: put!.Open(HotkeyEntry.ForItem(ThingAt(view, focus)!)); break;
            case Take: TakeUp(InGrid(view, focus)!); break;
            case Sort: bag.Order(PadBagOrder.Arrange, string.Empty); break;
            case PadPageFrame.PartBefore or PadPageFrame.PartAfter: _filter = (_filter + (action == PadPageFrame.PartAfter ? 1 : Filters.Length - 1)) % Filters.Length; break;
        }
    }

    // A direction that is held stops between the bag and the body.
    public bool Move(PadDirection direction, bool again) => again && Held is { } from && _walk[from, direction] is { } to && from.StartsWith(InBag, StringComparison.Ordinal) != to.StartsWith(InBag, StringComparison.Ordinal);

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
        var places = Body.Select(place => (place.Name, Id: OnBody + place.Slot, Box: new PadBox(Left + place.Column * PlacePitchX, PadPageFrame.Top + place.Row * PlacePitchY, PlacePitchX - PlaceGap, PlacePitchY - 6),
            Worn: view.Doll.FirstOrDefault(slot => slot.Slot == place.Slot)?.Entity)).ToArray();
        bool Takes(string? worn) => !choice || worn is not null && bag.Fits(worn);
        var ways = things.Where(thing => thing.Lit).Select(thing => (thing.Id, thing.Box, Field: 0)).Concat(places.Where(place => Takes(place.Worn)).Select(place => (place.Id, place.Box, Field: 1)))
            .Concat(choice ? [] : [(Sort, ButtonRow, 1)]).ToArray();
        _walk.Lay(ways);
        Settle(ways);
        // A direction in which nothing lies names the element itself, so the focus stays.
        string Way(string id, PadDirection direction) => _walk[id, direction] ?? id;
        PadElement Walked(PadElement element) => element with { Up = Way(element.Id, PadDirection.Up), Down = Way(element.Id, PadDirection.Down), Left = Way(element.Id, PadDirection.Left), Right = Way(element.Id, PadDirection.Right) };

        var elements = new List<PadElement>(Head(view)) { new("grid", PadElementKind.Grid, Grid) { Cells = (SessionHeroGrid.Columns, SessionHeroGrid.Rows) } };
        foreach (var (thing, id, lit, box) in things)
            elements.Add(Walked(new(id, PadElementKind.Thing, box, thing.Entity == _lifted ? string.Empty : CountOf(view, thing.Entity), Small) { TakesFocus = lit, Grey = !lit, Picture = thing.Entity == _lifted ? null : thing.Entity, Ink = thing.Broken ? PadPicture.Red : null }));
        foreach (var (name, id, box, worn) in places)
            elements.Add(Walked(new(id, PadElementKind.Thing, box) { Detail = name, Picture = worn, TakesFocus = Takes(worn), Grey = !Takes(worn) }));
        if (choice && ways.Length == 0) elements.Add(new("nothing", PadElementKind.Entry, ButtonRow, "Nothing here will do", Text) { Grey = true });
        if (!choice) elements.Add(Walked(new(Sort, PadElementKind.Entry, ButtonRow, SortWord, Text) { Centred = true, Button = ControllerButtons.L3, Detail = holds?.Invoke() == PadHoldMode.Toggle ? string.Empty : "hold", Part = layers().Filled(SortRow) }));
        elements.AddRange(Carried(view));
        elements.Add(new("panel", PadElementKind.Panel, Panel));
        if (ThingAt(view, Held) is { } open) elements.AddRange(Details(view, open)); else bag.LookAway();
        return elements;
    }

    internal static PadBox BoxOf(AreaGridItem thing) =>
        new(GridLeft + thing.Slot % SessionHeroGrid.Columns * Cell + 1, PadPageFrame.Top + thing.Slot / SessionHeroGrid.Columns * Cell + 1, thing.Width * Cell - 2, thing.Height * Cell - 2);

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
        layers().Open(new PadBagMovePage(bag, thing, layers()));
    }

    private static AreaDollSlot? WornAt(AreaInventoryView view, string? id) => id is not null && id.StartsWith(OnBody, StringComparison.Ordinal) ? view.Doll.FirstOrDefault(slot => OnBody + slot.Slot == id && slot.Entity is not null) : null;

    // The focus stays in the bag: a thing that went or is passed over now hands it to the nearest one. While none is lit a place of the body has it.
    private void Settle((string Id, PadBox Box, int Field)[] ways)
    {
        var now = Held;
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
        ? [new("which", PadElementKind.Title, new(Left, 96, 1728, 56), "Choose a thing", 34)]
        : frame.Elements(PadTab.Inventory, [.. Filters.Select((filter, i) => $"{filter.Name} {view.Grid.Count(thing => Lit(thing.Entity, i))}")], _filter);

    // Gold and ammunition, load and speed, and the two ratings, as the original's window has them.
    private IEnumerable<PadElement> Carried(AreaInventoryView view)
    {
        var lines = bag.Texts.Lines(view.Carry, view.Speed);
        int Ammo(int type) => type < view.Ammo.Count ? view.Ammo[type] : 0;
        string[] rows =
        [
            string.Create(CultureInfo.InvariantCulture, $"Gold {view.Gold}, arrows {Ammo(0)}, bullets {Ammo(1)}"), string.Create(CultureInfo.InvariantCulture, $"Charges {Ammo(2)}, fuel {Ammo(3)}"),
            .. lines, view.HeroRatings is { } ratings ? string.Create(CultureInfo.InvariantCulture, $"Damage {ratings.Damage}, armour {ratings.Armour}") : string.Empty,
            .. view.Unplaced.Count > 0 ? ["No room in the bag: " + string.Join(", ", view.Unplaced)] : Array.Empty<string>(),
        ];
        return rows.Where(row => row.Length > 0).Select((row, i) => new PadElement($"carried {i}", PadElementKind.Label, new(Left, 718 + i * 24, ButtonRow.Width, 26), row, Small));
    }

    private IEnumerable<PadElement> Details(AreaInventoryView view, string item)
    {
        var (x, width) = (Panel.X + Side, Panel.Width - 2 * Side);
        var told = bag.Describe(item, focused: true);
        yield return new("name", PadElementKind.Title, new(x, Panel.Y + 12, width, 92), NameOf(view, item), 34) { Ink = InkOf(told) };
        yield return new("kind", PadElementKind.Label, new(x, Panel.Y + 104, width, 32), KindOf(view, item, told), Text);
        yield return new("picture", PadElementKind.Thing, new(x, Panel.Y + 144, width, 168)) { Picture = item, TakesFocus = false };
        var beside = (view.Pc.FirstOrDefault(line => line.Entity == item)?.WearSlots ?? []).Select(slot => view.Doll.FirstOrDefault(worn => worn.Slot == slot)?.Entity).OfType<string>().ToArray();
        var (top, bottom) = (Panel.Y + 324, Panel.Bottom - 12);
        if (beside.Length == 0) { yield return new("lines", PadElementKind.Reading, new(x, top, width, bottom - top), LinesOf(view, item, told), Text); yield break; }
        const double gap = 20;
        var column = (width - gap) / 2;
        // The lines of both begin in one row, so that like stands beside like.
        const double under = 68;
        yield return new("this", PadElementKind.Label, new(x, top, column, 62), "This one", Text) { Marked = true };
        yield return new("lines", PadElementKind.Reading, new(x, top + under, column, bottom - top - under), LinesOf(view, item, told), Text);
        var height = (bottom - top) / beside.Length;
        for (var i = 0; i < beside.Length; i++)
        {
            var worn = bag.Describe(beside[i], focused: false);
            yield return new($"worn name {i}", PadElementKind.Label, new(x + column + gap, top + i * height, column, 62), "Worn: " + NameOf(view, beside[i]), Text) { Marked = true };
            yield return new($"worn lines {i}", PadElementKind.Reading, new(x + column + gap, top + i * height + under, column, height - under - 6), LinesOf(view, beside[i], worn), Text);
        }
    }

    private string NameOf(AreaInventoryView view, string item) => bag.Describe(item, focused: false)?.Name
        ?? view.Grid.FirstOrDefault(thing => thing.Entity == item)?.Name ?? view.Doll.FirstOrDefault(slot => slot.Entity == item)?.Name ?? string.Empty;

    // The colour the game gives the name; a word below it tells the same.
    private static PadColour? InkOf(AreaItemDescription? told) => told?.Colour switch { AreaMessageColour.Magick => PadPicture.Blue, AreaMessageColour.Hexed => PadPicture.Red, _ => null };

    private string KindOf(AreaInventoryView view, string item, AreaItemDescription? told)
    {
        var kind = (item == SessionHeroGrid.GoldEntity ? SessionItemType.Gold : bag.TypeOf(item)) switch
        {
            SessionItemType.Weapon => "Weapon", SessionItemType.Ammo => "Ammunition", SessionItemType.Armor => "Clothes", SessionItemType.Gold => "Money", SessionItemType.Food => "Potion or food",
            SessionItemType.Scroll => "Scroll", SessionItemType.Key or SessionItemType.KeyRing => "Key", SessionItemType.Written => "Paper", _ => "Thing",
        };
        var colour = told?.Colour switch { AreaMessageColour.Magick => "magickal", AreaMessageColour.Hexed => "hexed", _ => null };
        return string.Join(", ", new[] { kind, colour, view.Grid.Any(thing => thing.Entity == item && thing.Broken) ? "broken" : null }.OfType<string>());
    }

    // The game's own lines of a thing, each once and none that is empty; of a thing whose script declines them the weight alone, which the load above counts too.
    private string LinesOf(AreaInventoryView view, string item, AreaItemDescription? told)
    {
        var lines = told?.Lines ?? new AreaItemLines(Weight: bag.Describe(item, focused: false)?.Lines?.Weight ?? string.Empty);
        var heavy = view.HeroRatings is { WeaponTooHeavy: true } ratings && view.Doll.Any(slot => slot.Slot == EquipmentSlot.Weapon && slot.Entity == item) ? bag.Texts.MinimumStrength(ratings.WeaponMinimumStrength) : string.Empty;
        return string.Join("\n", new[] { lines.Second, lines.Speed, lines.Third, lines.ThirdRight, lines.Weight, lines.HitPoints.Length > 0 ? "Condition: " + lines.HitPoints : string.Empty, heavy }.Where(line => line.Length > 0));
    }

    // What A does with the thing at an element, and its word; null when the game has no one act for it.
    private (string Word, Action Do)? MainOf(AreaInventoryView view, string? id)
    {
        if (id == Sort) return (SortWord, () => bag.Order(PadBagOrder.Arrange, string.Empty));
        if (ThingAt(view, id) is not { } item) return null;
        if (choice) return ("Choose", () => bag.Order(PadBagOrder.Choose, item));
        if (WornAt(view, id) is { } worn) return ("Take off", () => bag.Order(PadBagOrder.TakeOff, item, worn.Slot));
        if (view.Pc.FirstOrDefault(line => line.Entity == item) is not { } thing) return null;
        if (thing.WearSlots is [var only]) return ("Wear", () => bag.Order(PadBagOrder.Wear, item, only));
        if (thing.WearSlots.Count > 1) return ("Wear", () => AskHand(item));
        if (thing.Written) return ("Read", () => bag.Order(PadBagOrder.Read, item));
        return thing.Lockpick ? ("Use lockpicks", () => bag.Order(PadBagOrder.PickLock, item)) : UseOf(item);
    }

    // Nearly every use in the game asks for a target. Food and what heals go to the hero at once, as by the right button; a scroll or a device could harm him, so it asks.
    // A thing whose use is a throw has no entry yet (#6684).
    private (string Word, Action Do)? UseOf(string item) => bag.UseFacts(item) is not { CanUseBox: true, UseIsThrow: false } facts ? null
        : ("Use", () => bag.Order(Asks(facts) ? PadBagOrder.Aim : PadBagOrder.Use, item));

    private static bool Asks(AreaItemUseFacts facts) => facts.Wearable || facts.NeedsTarget && facts is not ({ Type: AreaItemUseFacts.FoodType } or { HealingKit: true });

    // The list begins at its first entry each time, not where it was left: that could be Drop.
    private void Ask(string title, Func<IReadOnlyList<PadShortListEntry>> choices)
    {
        layers().Open(new PadShortListPage(Menu, title, choices, layers()));
        if (choices() is [var first, ..]) layers().SetFocus(Menu, first.Row.Id);
    }

    private void AskHand(string item) => Ask("On which hand?", () => bag.View is not { } view || view.Pc.FirstOrDefault(line => line.Entity == item) is not { } ring ? []
        : [.. ring.WearSlots.Select(slot => new PadShortListEntry(new("hand " + slot, Body.First(place => place.Slot == slot).Name)
        {
            Detail = view.Doll.FirstOrDefault(worn => worn.Slot == slot)?.Entity is { } there ? NameOf(view, there) : "nothing there",
        }, () => bag.Order(PadBagOrder.Wear, item, slot)))]);

    // The menu of a thing: what A does and the rest the game can do with it here.
    private IReadOnlyList<PadShortListEntry> Entries(string? id)
    {
        if (bag.View is not { } view || ThingAt(view, id) is not { } item) return [];
        var entries = new List<PadShortListEntry>();
        void Add(string name, string detail, bool grey, Action act) => entries.Add(new(new("do " + name, name) { Detail = detail, Grey = grey }, act));
        if (MainOf(view, id) is { } main) Add(main.Word, string.Empty, false, main.Do);
        var facts = bag.UseFacts(item);
        // A worn thing or one to wear can have a use besides.
        if (facts is { Wearable: true } && UseOf(item) is { } use) Add(use.Word, string.Empty, false, use.Do);
        if (facts is { NeedsTarget: true, CanUseBox: true, Wearable: false, UseIsThrow: false, Lockpick: false })
        {
            var asks = Asks(facts);
            Add(asks ? "Use on yourself" : "Use on another", string.Empty, false, () => bag.Order(asks ? PadBagOrder.Use : PadBagOrder.Aim, item));
        }
        if (view.Pc.FirstOrDefault(line => line.Entity == item) is { Repairable: true })
        {
            var forecast = bag.RepairForecast(item);
            Add("Repair", forecast is null ? string.Empty : RepairWords(forecast), forecast is { Cannot: not GameSessionFailure.None }, () => bag.Order(PadBagOrder.Repair, item));
        }
        if (InGrid(view, id) is { } placed) Add("Move in the bag", string.Empty, false, () => TakeUp(placed));
        if (put is not null)
        {
            var why = put.Refusal(HotkeyEntry.ForItem(item));
            Add(PadPutPage.Title, why?.Short ?? "as Y does", why is not null, () => put.Open(HotkeyEntry.ForItem(item)));
        }
        // How many of a pile, and whether the thing can be dropped at all, the game asks and tells itself.
        Add("Drop", string.Empty, false, () => bag.Order(PadBagOrder.Drop, item, WornAt(view, id)?.Slot));
        return entries;
    }

    /// <summary>What the player is told after the bag was put in order.</summary>
    public static string WordsOf(SessionGridArrangement arranged)
    {
        ArgumentNullException.ThrowIfNull(arranged);
        return arranged.Disposition == GameSessionDisposition.Rejected ? AreaInventoryHost.Refusal(arranged.Failure) : arranged.NoRoom ? "There is no room to put the bag in order."
            : arranged.Moved == 0 ? "The bag is in order already." : "The bag is in order.";
    }

    private static string RepairWords(SessionRepairForecast forecast) => forecast.Cannot != GameSessionFailure.None ? AreaInventoryHost.Refusal(forecast.Cannot)
        : forecast.Status != ItemRepairStatus.Repaired ? "restores nothing"
        : string.Create(CultureInfo.InvariantCulture, $"mends {forecast.Mends}{(forecast.Loses > 0 ? $", loses {forecast.Loses} for good" : "")}{(forecast.TakesFate ? ", takes the fate point" : "")}");
}
