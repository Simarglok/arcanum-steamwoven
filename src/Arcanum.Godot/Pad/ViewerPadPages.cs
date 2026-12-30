using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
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
    /// <summary>The open window of the rest, what it runs, and the clock of the game; null while it is closed.</summary>
    (AreaSleepPanel Window, AreaRestFlow Flow, ClockSnapshot Clock)? Rest { get; }
    FateWindow Fate { get; }
    /// <summary>The window that asks how many of a pile go, and what the pile is.</summary>
    (IAreaQuantityHost Host, string Name)? AskingPile { get; }
    /// <summary>The window of the bag; null before it was opened for the first time.</summary>
    AreaInventoryPanel? Bag { get; }
    ViewerHeroItems HeroItems { get; }
    /// <summary>What came of the last time the bag was put in order.</summary>
    SessionGridArrangement? Arranged { get; }
    /// <summary>The picture a thing has in the bag, in HD or as the original drew it.</summary>
    Texture2D? ItemPicture(string item);
}

/// <summary>The frame of the pages, the logbook, the rest, the fate points and the quantity box for the pad. Every order goes the way of a key or a click.</summary>
internal sealed class ViewerPadPages : IPadPagesPort, IPadLogbookPort, IPadRestPort, IPadFatePort, IPadAmountPort
{
    // Set by the pad when it takes the pages as a part of it, before anything is asked.
    private ViewerPad _pad = null!;
    private readonly IViewerPadPagesHost _client;
    private readonly PadAmountPage _amount;
    private readonly ViewerPadBag _bag;
    private readonly PadFatePage _fate;
    private readonly ViewerPadSchematics _schematics;

    public ViewerPadPages(IViewerPadPagesHost client)
    {
        _client = client;
        (Frame, _amount, LandMap) = (new(this), new(this), new(client, () => client.MessageLog, Measure));
        _bag = new(client, Frame) { Seconds = () => Seconds };
        _fate = new(this, Frame, () => _pad.Layers.Held(PadPageFrame.ScreenOf(PadTab.Fate)));
        _schematics = new(client, Measure);
    }

    internal void PartOf(ViewerPad pad) => _pad = pad;

    /// <inheritdoc cref="IViewerPadPagesHost.Reading"/>
    internal AreaReadingPanel? Reading => _client.Reading;

    /// <summary>The message the log told last.</summary>
    internal object? LastPosted => _client.MessageLog.LastPosted;

    public PadPageFrame Frame { get; }

    public ViewerPadLandMap LandMap { get; }

    /// <summary>The picture of a thing or the icon of a spell for the canvas.</summary>
    public Texture2D? Picture(string item) => ViewerPadSpells.IconOf(item) is { } icon ? _client.InterfacePicture(icon)
        : PadSchematicsPage.PrototypeOf(item) is { } prototype ? _client.PrototypePicture(prototype) : _client.ItemPicture(item);

    public IReadOnlyList<IPadPage> Pages
    {
        get
        {
            var (logbook, rest, map, schematics) = (PadPageFrame.ScreenOf(PadTab.Logbook), PadPageFrame.ScreenOf(PadTab.Rest), PadPageFrame.ScreenOf(PadTab.Map), PadPageFrame.ScreenOf(PadTab.Schematics));
            var editor = new ViewerPadCharacter(_client, Measure, creation: true);
            return
            [
                new PadLogbookPage(this, Frame, () => _pad.Layers.Held(logbook), id => _pad.Layers.SetFocus(logbook, id)),
                new PadBagPage(_bag, Frame, choice: false, () => _pad.Layers, _pad.Put, () => _pad.Controllers.Settings.Preferences.Holds),
                new PadBagPage(_bag, Frame, choice: true, () => _pad.Layers),
                new PadCharacterPage(new ViewerPadCharacter(_client, Measure, creation: false), Frame, () => _pad.Layers, put: _pad.Put),
                new PadCharacterPage(editor, Frame, () => _pad.Layers, editor.Finish),
                new PadReadingPage(new ViewerPadReading(_pad, _client), () => Frame.Return(PadTab.Inventory)),
                new PadRestPage(this, Frame, () => _pad.Layers.Held(rest)),
                _fate,
                new PadLandMapPage(LandMap, Frame, () => _pad.Layers.Held(map), id => _pad.Layers.SetFocus(map, id), (cursor, open) => { if (open) _pad.Layers.Open(cursor); else _pad.Layers.Close(cursor.Layer.Id); }),
                new PadSchematicsPage(_schematics, Frame, () => _pad.Layers.Held(schematics), id => _pad.Layers.SetFocus(schematics, id)),
                new PadSpellsPage(new ViewerPadSpells(_pad.Scene, _client, Measure), Frame, () => _pad.Layers.Held(PadPages.Spells), id => _pad.Layers.SetFocus(id), _pad.Put),
            ];
        }
    }

    /// <summary>The quantity box while the game asks how many; else null.</summary>
    public PadAmountPage? Amount => _amount.Asked ? _amount : null;

    public double Seconds => _pad.ControllerNow;
    public double Measure(string text, double size, bool heavy) => _pad.EnsureCanvas().Measure(text, size, heavy);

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
    public IReadOnlyList<AreaMessageEntry> Messages => _client.MessageLog.History;
    public int MessagesKept => _client.MessageLog.Kept;

    public PadRest? Rest => _client.Rest is not var (window, flow, clock) || flow.Run is not { } run ? null
        : new(window._labels, run, flow.Bed is not null, clock.GameTimestampMs, clock.Year - clock.DayIndex / ClockCalendar.YearDays);
    public void PressLength(int length) => _client.Rest?.Window.Press(length);

    public FateState? Fate => _client.Fate.Fate;
    public string FateName(FateKind kind) => _client.Fate.Content!.Texts.Line((int)kind);
    public void PressFate(FateKind kind) => _client.Fate.Press(kind);
    public void AskHealing(bool open) => _pad.Ask(_fate.Question, open);

    PadAmount? IPadAmountPort.Amount => _client.AskingPile is { } asking && asking.Host.Quantity is { } count ? new(asking.Name, count) : null;
    // As the original's buttons and keys of the question (GB12).
    public bool Locked => _client.AnotherHasTheTurn;
    public void Press(QuantityAction action) => _client.AskingPile?.Host.PressQuantity(action);
    public void Accept() => _client.AskingPile?.Host.AcceptQuantity();
    public void Cancel() => _client.AskingPile?.Host.CancelQuantity();
}
