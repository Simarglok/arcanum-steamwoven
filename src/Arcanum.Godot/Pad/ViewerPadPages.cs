using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadPages"/> asks of the client.</summary>
internal interface IViewerPadPagesHost : IViewerPadLandMapHost, IViewerPadSchematicsHost, IViewerPadSpellsHost, IViewerPadSheetHost
{
    /// <summary>A press on a window's button of the bar: it opens the window by the function its key uses, and closes an open one.</summary>
    void PressButton(AreaBarButton button);
    /// <summary>The key of the spells: shows their pane or hides it.</summary>
    void PressSpells(bool open);
    string? SpellsRefusal { get; }
    bool SpellsShown { get; }
    /// <summary>What the last press on the bar was refused for; it begins with the name of the button.</summary>
    string? BarNotice { get; }
    bool WindowOpen(InterfaceMode mode);
    /// <summary>The window of the reading, open or not; null before the first document.</summary>
    AreaReadingPanel? Reading { get; }
    bool FateOpen { get; }
    /// <summary>The map waits for the hero to end the step, or for its files, and opens by itself.</summary>
    bool MapComes { get; }
    /// <summary>It is its files that the map waits for.</summary>
    bool MapIsRead { get; }
    (bool Dead, bool Unconscious) HeroDown { get; }
    /// <summary>The part of the open logbook; null while it is closed.</summary>
    AreaLogbookView? Logbook { get; }
    void ChooseLogbookTab(AreaLogbookTab tab);
    /// <summary>Keeps how the player looks at the logbook, among the settings.</summary>
    void KeepLogbook(LogbookLook look);
    /// <summary>The open window of the rest, what it runs, the clock of its game (null once another one was loaded), the life of the hero and the time of its steps; null while it is closed.</summary>
    (AreaSleepPanel Window, AreaRestFlow Flow, Func<ClockSnapshot?> Clock, AreaLife Life, long NowMs)? Rest { get; }
    FateWindow Fate { get; }
    /// <summary>The window that asks how many of a pile go, and the move it asks for.</summary>
    (IAreaQuantityHost Host, AreaQuantityMove Move)? AskingPile { get; }
    /// <summary>The window of the bag; null before it was opened for the first time.</summary>
    AreaInventoryPanel? Bag { get; }
    /// <summary>The window of trade while it shows the belongings of a companion of the hero; else null.</summary>
    AreaBarterPanel? Belongings { get; }
    /// <summary>The hero's companions in their order, and who of them shows his belongings.</summary>
    IReadOnlyList<PadExchangeCompanion> Companions { get; }
    /// <summary>The window's own button to the next companion, or the one before.</summary>
    void TurnCompanion(bool next);
    ViewerHeroItems HeroItems { get; }
    /// <summary>The open window of trade with a merchant, in the world or in the shop before a new game; else null.</summary>
    ViewerOpenTrade? TradeWith(bool shop);
    /// <summary>The things in that shop.</summary>
    ViewerShopItems ShopItems { get; }
    /// <summary>The open window of a townsperson who identifies or repairs; else null.</summary>
    (AreaItemServicePanel Panel, AreaItemService Model)? Service { get; }
    /// <summary>The pocket the hero picks, and his attempts at pockets.</summary>
    ViewerPocket Pocket { get; }
    /// <summary>What an attempt on this person would meet now; null while the map's AI host does not know them.</summary>
    SessionPickPocketVictim? PocketVictim(string npc);
    /// <summary>The picture a thing has in the bag or on the body, in HD or as the original drew it.</summary>
    Texture2D? ItemPicture(string item, bool worn);
    /// <summary>The pictures of things by their art; null while they do not read.</summary>
    AreaItemIcons? ItemIcons { get; }
}

/// <summary>The frame of the pages, the logbook, the rest, the fate points and the quantity box for the pad. Every order goes the way of a key or a click.</summary>
internal sealed class ViewerPadPages : IPadPagesPort, IPadLogbookPort, IPadRestPort, IPadFatePort, IPadAmountPort
{
    // Set by the pad when it takes the pages as a part of it, before anything is asked.
    private ViewerPad _pad = null!;
    private readonly IViewerPadPagesHost _client;
    private readonly PadAmountPage _amount;
    private readonly ViewerPadBag _bag;
    private readonly ViewerPadExchange _search, _belongings;
    private readonly ViewerPadTrade _trade, _shop;
    private readonly ViewerPadService _service;
    private readonly ViewerPadPocket _pocket;
    private readonly PadFatePage _fate;
    private readonly PadRestPage _rest;
    private readonly ViewerPadSchematics _schematics;
    private readonly ViewerPadSums _sums = new();
    private readonly ViewerPadShapes _shapes = new();

    public ViewerPadPages(IViewerPadPagesHost client)
    {
        _client = client;
        (Frame, _amount, LandMap) = (new(this), new(this), new(client, () => client.MessageLog));
        TownMap = new(client, LandMap);
        _bag = new(client, Frame) { Seconds = () => Seconds, Letters = Measure, ThrowNow = () => _pad.Turn.Throw, GivingNow = item => _pad._choice.Giving(item) };
        (_search, _belongings) = (new(client, Frame, companions: false) { Seconds = () => Seconds, Letters = Measure }, new(client, Frame, companions: true) { Seconds = () => Seconds, Letters = Measure });
        (_trade, _shop) = (new(client, Frame, shop: false) { Seconds = () => Seconds, Letters = Measure }, new(client, Frame, shop: true) { Seconds = () => Seconds, Letters = Measure });
        _service = new(client, Frame) { Seconds = () => Seconds, Letters = Measure };
        _pocket = new(client, Frame) { Seconds = () => Seconds, Letters = Measure };
        _fate = new(this, Frame, () => _pad.Layers.Held(PadPageFrame.ScreenOf(PadTab.Fate)));
        _rest = new(this, Frame, () => _pad.Layers);
        _schematics = new(client, Measure);
    }

    internal void PartOf(ViewerPad pad) => _pad = pad;

    /// <summary>Once a frame, on every screen: an attempt at a pocket may be made after its window is gone, and a rest ends with its own.</summary>
    internal void Follow() { _pocket.Follow(); _rest.Follow(); }

    /// <inheritdoc cref="ViewerPadPocket.Tells"/>
    internal bool TellsPocket(string item, bool plant, bool inHand) => _pocket.Tells(item, plant, inHand);

    /// <inheritdoc cref="ViewerPadBag.Repairs"/>
    internal bool TellsRepair => _bag.Repairs;

    /// <summary>The window of things is not seen behind the pad's own window of a search, which leaves the world in view. Closed it already stands back, so it is never seen first.</summary>
    internal void StandBack(bool plays, IPadPage shown) { if (_client.Bag is { } bag) bag.StandsBack = plays && (!bag.IsOpen || shown is PadExchangePage); }

    /// <inheritdoc cref="IViewerPadPagesHost.Reading"/>
    internal AreaReadingPanel? Reading => _client.Reading;

    /// <summary>The message the log told last.</summary>
    internal object? LastPosted => _client.MessageLog.LastPosted;

    public PadPageFrame Frame { get; }

    /// <inheritdoc cref="IViewerPadSpellsHost.InterfacePicture"/>
    internal Texture2D? InterfacePicture(int art) => _client.InterfacePicture(art);

    public ViewerPadLandMap LandMap { get; }

    public ViewerPadTownMap TownMap { get; }

    /// <summary>The picture of a thing or the icon of a spell for the canvas.</summary>
    public Texture2D? Picture(string item) => ViewerPadSpells.IconOf(item) is { } icon ? _client.InterfacePicture(icon)
        : PadSchematicsPage.PrototypeOf(item) is { } prototype ? _client.PrototypePicture(prototype)
        : PadThingNames.WornOf(item) is { } worn ? _client.ItemPicture(worn, worn: true) : PadThingNames.PlaceOf(item) is { } place ? _shapes.Of(_client.Bag?._area.Look, place) : PadThingNames.SumOf(item) is { } sum ? _sums.Of(_client.ItemIcons, sum) : _client.ItemPicture(item, worn: false);

    /// <summary>The spells of the hero, for their page and for the row over his health.</summary>
    internal ViewerPadSpells Spells => field ??= new(_pad.Scene, _client, Measure);

    public IReadOnlyList<IPadPage> Pages
    {
        get
        {
            var schematics = PadPageFrame.ScreenOf(PadTab.Schematics);
            var editor = new ViewerPadCharacter(_client, () => _pad.Look, Measure, creation: true);
            return
            [
                new PadLogbookPage(this, Frame, () => _pad.Layers),
                new PadBagPage(_bag, Frame, choice: false, () => _pad.Layers, _pad.Put),
                new PadBagPage(_bag, Frame, choice: true, () => _pad.Layers),
                new PadCharacterPage(new ViewerPadCharacter(_client, () => _pad.Look, Measure, creation: false), Frame, () => _pad.Layers, put: _pad.Put),
                new PadCharacterPage(editor, Frame, () => _pad.Layers, editor.Finish),
                new PadExchangePage(_search, Frame, companions: false, () => _pad.Layers),
                new PadExchangePage(_belongings, Frame, companions: true, () => _pad.Layers),
                new PadTradePage(_trade, Frame, shop: false, () => _pad.Layers),
                new PadTradePage(_shop, Frame, shop: true, () => _pad.Layers),
                new PadPocketPage(_pocket, Frame, () => _pad.Layers),
                new PadServicePage(_service, ItemServiceKind.Identify, () => _pad.Layers),
                new PadServicePage(_service, ItemServiceKind.Repair, () => _pad.Layers),
                new PadReadingPage(new ViewerPadReading(_pad, _client), () => Frame.Return(PadTab.Inventory)),
                _rest,
                _fate,
                new PadLandMapPage(LandMap, Frame, () => _pad.Layers, Measure, () => _pad.Look),
                new PadTownMapPage(TownMap, Frame, () => _pad.Layers, Measure, () => _pad.Look),
                new PadSchematicsPage(_schematics, Frame, () => _pad.Layers.Held(schematics), id => _pad.Layers.SetFocus(schematics, id)),
                new PadSpellsPage(Spells, Frame, () => _pad.Layers.Held(PadPages.Spells), id => _pad.Layers.SetFocus(id), _pad.Put),
            ];
        }
    }

    /// <summary>The quantity box while the game asks how many; else null.</summary>
    public PadAmountPage? Amount => _amount.Asked ? _amount : null;

    public double Seconds => _pad.ControllerNow;
    public double Measure(string text, double size, bool heavy) => _pad.Measure(text, size, heavy);

    public (PadOpening Opening, string Why) Open(PadTab tab)
    {
        if (IsOpen(tab)) return (PadOpening.Opened, string.Empty);
        var (log, notice) = (_client.MessageLog, (string?)null);
        var before = log.LastPosted;
        if (ButtonOf(tab) is { } button) { _client.PressButton(button); notice = _client.BarNotice; }
        else if ((notice = _client.SpellsRefusal) is null) _client.PressSpells(open: true);
        if (IsOpen(tab)) return (PadOpening.Opened, string.Empty);
        if (tab == PadTab.Map && _client.MapComes) return (PadOpening.Waits, _client.MapIsRead ? "it is still being read and opens by itself" : string.Empty);
        return (PadOpening.Refused, log.LastPosted is { } told && !ReferenceEquals(told, before) ? told.Title : _client.HeroDown is { Dead: true } ? "the hero is dead" : _client.HeroDown.Unconscious ? "the hero is unconscious"
            : notice is null ? string.Empty : notice[(notice.IndexOf(": ", StringComparison.Ordinal) + 2)..]);
    }

    public void Close(PadTab tab)
    {
        if (!IsOpen(tab)) return;
        if (ButtonOf(tab) is { } button) _client.PressButton(button); else _client.PressSpells(open: false);
    }

    // The button of the bar for a page; the spells have only a toggle there, so they go by their key.
    private static AreaBarButton? ButtonOf(PadTab tab) => tab switch
    {
        PadTab.Inventory => AreaBarButton.Inventory, PadTab.Character => AreaBarButton.Character, PadTab.Schematics => AreaBarButton.Schematics, PadTab.Logbook => AreaBarButton.Logbook,
        PadTab.Map => AreaBarButton.Map, PadTab.Rest => AreaBarButton.Sleep, PadTab.Fate => AreaBarButton.FatePoints, _ => null
    };

    private bool IsOpen(PadTab tab) => tab switch
    {
        PadTab.Inventory => _client.WindowOpen(InterfaceMode.Inventory), PadTab.Character => _client.WindowOpen(InterfaceMode.Character), PadTab.Schematics => _client.WindowOpen(InterfaceMode.Schematic),
        PadTab.Logbook => _client.WindowOpen(InterfaceMode.Logbook), PadTab.Map => _client.WindowOpen(InterfaceMode.WorldMap), PadTab.Rest => _client.WindowOpen(InterfaceMode.Sleep),
        PadTab.Spells => _client.SpellsShown, _ => _client.FateOpen,
    };

    public string? Refusal => _client.AnotherHasTheTurn ? "No page opens in the turn of another" : null;
    public bool SpellsShown => _client.SpellsShown;

    public AreaLogbookView? View => _client.Logbook;
    public void Choose(AreaLogbookTab tab) => _client.ChooseLogbookTab(tab);
    public LogbookLook Kept => _pad.Controllers.Settings.Preferences.Logbook;
    public void Keep(LogbookLook look) => _client.KeepLogbook(look);
    public IReadOnlyList<AreaMessageEntry> Messages => _client.MessageLog.History;
    public int MessagesKept => _client.MessageLog.Kept;

    public PadRest? Rest
    {
        get
        {
            if (_client.Rest is not var (window, flow, time, life, now) || flow.Run is not { } run || time() is not { } clock) return null;
            return new(window._labels, run, flow.Bed is not null, clock.GameTimestampMs, clock.Year - clock.DayIndex / ClockCalendar.YearDays)
            {
                Life = life, Now = () => time()?.GameTimestampMs,
                Coming = Moves && run.DueMs is { } due ? Math.Clamp(1 - (due - now) / (double)AreaRestRun.StepGapMs, 0, 1) : 0,
            };
        }
    }
    public bool Moves => _pad.Hud.Marks().Motion == FightMarksMotion.Full;
    public void PressLength(int length) => _client.Rest?.Window.Press(length);

    public FateState? Fate => _client.Fate.Fate;
    public string FateName(FateKind kind) => _client.Fate.Content!.Texts.Line((int)kind);
    public void PressFate(FateKind kind) => _client.Fate.Press(kind);
    public void AskHealing(bool open) => _pad.Ask(_fate.Question, open);

    PadAmount? IPadAmountPort.Amount => _client.AskingPile is { } asking && asking.Host.Quantity is { } count
        ? new(asking.Move.Name, count, asking.Move.BarterSell is { } sell ? _trade.Each(asking.Move.Item, sell) ?? _shop.Each(asking.Move.Item, sell) : null) : null;
    // As the original's buttons and keys of the question (GB12).
    public bool Locked => _client.AnotherHasTheTurn;
    public void Press(QuantityAction action) => _client.AskingPile?.Host.PressQuantity(action);
    public void Accept() => _client.AskingPile?.Host.AcceptQuantity();
    public void Cancel() => _client.AskingPile?.Host.CancelQuantity();
}
