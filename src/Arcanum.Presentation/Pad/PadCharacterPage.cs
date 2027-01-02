using Arcanum.Input;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the character asks of the game and orders it.</summary>
public interface IPadCharacterPort : IPadLookPort
{
    /// <summary>Another value whenever the open sheet may have changed; null while none is open.</summary>
    object? Stamp { get; }
    /// <summary>The sheet of the hero or of the draft of a new character; null for another person's.</summary>
    PadHeroPages? Hero { get; }
    /// <summary>What one step more or back would answer now, by the rules of the points; nothing changes. Null for another person's sheet.</summary>
    PointChange? Point(AdvancementTrack track, int index, bool spend);
    /// <summary>Another person's sheet, only to look at.</summary>
    AreaNpcSheetPages? Person { get; }
    AreaCharacterSheetTexts Texts { get; }
    /// <summary>The name of the picture of the one whose sheet is open; null when there is none to show.</summary>
    string? Portrait => null;
    AreaSpellsPageView? College(int college);
    /// <summary>A press on the + or − of a line, by the function the original's button uses.</summary>
    void Press(AreaSheetPage page, int row, bool spend);
    /// <summary>A press on a levelling scheme.</summary>
    void Choose(int scheme);
    /// <summary>Another companion's sheet can take the place of this one, as by the arrows of the original.</summary>
    bool CanTurn { get; }
    void Turn(bool next);
    /// <summary>Keeps the points that were given since the sheet opened, as shutting it and opening it again does.</summary>
    void Keep();
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The character sheet in four parts: the attributes with what follows from them, the skills (<see cref="PadCharacterLook"/>), the spells (<see cref="PadSpellsTab"/>) and the schematics (<see cref="PadSchematicsTab"/>); a panel explains what has the focus. A spends a point, on the last two
/// parts where the spell or the sheet itself stands, X takes one back down to what stood there when the sheet opened, Y shows the levelling schemes. The same page shows another person, without a button that changes something, and is the editor of a new character. The floor of the points and
/// their rules are the session's; only the question before they are kept is the pad's.
/// </summary>
/// <param name="finish">Of a new character: goes on (true) or back (false), as the two buttons of the original's editor. Null for the sheet in the game.</param>
/// <param name="put">Lays a skill or a spell on one of the ten buttons; null where that is not asked.</param>
/// <param name="spells">What the hero does with his spells; null for a new character.</param>
public sealed class PadCharacterPage(IPadCharacterPort game, PadPageFrame frame, Func<IPadLayers> layers, IPadSchematicsPort schematics, Action<bool>? finish = null, PadPutPage? put = null, IPadSpellsPort? spells = null) : IPadPage
{
    public const string Add = "add", TakeBack = "take back", ToButton = "to button", Free = "free the button", Schemes = "schemes", Accept = "accept";
    public const string Enter = "enter", Cast = "cast", End = "end", EndPlace = "end of a place", OfPlace = "place", Build = "build", SpellToButton = "spell to button", FreeSpell = "free the button of the spell";
    private const double Left = 96, AcceptHeight = 72, Room = 10;
    private const int Spells = 2, Schematics = 3;
    private static readonly PadBox AcceptBox = PadCharacterLook.Panel with { Y = PadCharacterLook.Panel.Bottom - AcceptHeight, Height = AcceptHeight };
    // The last lamp of the points goes out and comes back in this time; a bought step fills in the other.
    private const double Blink = 2, Fills = .16;
    private static readonly string[] PartNames = ["Attributes", "Skills", "Spells", "Schematics"];

    private static readonly PromptEntry[] Rows =
    [
        PadLayer.Row(Add, "Add a point", ControllerButtons.A), PadLayer.Row(Enter, "To its spells", ControllerButtons.A), PadLayer.Row(Cast, "Cast", ControllerButtons.A, End, "End the spell") with { HeldAfter = PadLayer.LongHold },
        PadLayer.Row(OfPlace, "End the spell", ControllerButtons.A, EndPlace, "End the spell") with { HeldAfter = PadLayer.LongHold, HeldToggles = true, FingerHolds = true }, PadLayer.Row(Build, "Build it", ControllerButtons.A),
        PadLayer.Row(TakeBack, "Take back", ControllerButtons.X), PadLayer.Row(ToButton, "To a button", ControllerButtons.X, Free, "free it") with { HeldAfter = PadLayer.LongHold },
        PadLayer.Row(SpellToButton, "To a button", ControllerButtons.Y, FreeSpell, "free it") with { HeldAfter = PadLayer.LongHold }, PadLayer.Row(Schemes, "Schemes", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
    ];

    private PadParts? _parts;
    private PadSpellsTab? _spells;
    private PadSchematicsTab? _schematics;
    // Where the focus came from to the button under the panel.
    private string? _before;
    private object? _stamp;
    private PadCharacterSheet? _sheet;
    private int _part;
    // The line on which X took a point back: there X has no second meaning until the focus has moved, else one press too many would go on to the buttons.
    private string? _returned;
    // The line a step was bought on last, and how long ago.
    private (string? Line, double Ago) _bought;
    private double _clock;

    public PadLayer Layer { get; } = finish is null ? PadPageFrame.Layer(PadTab.Character, parts: true, Rows)
        : new(PadPages.NewCharacter, [.. Rows, .. PadPageFrame.PartRows]) { CoversWorld = true, MenuActs = false, Unnamed = [PadPageFrame.PartBefore, PadPageFrame.PartAfter] };

    /// <summary>The open sheet, read anew when the game changed it.</summary>
    private PadCharacterSheet? Sheet
    {
        get
        {
            if (game.Stamp is var stamp && !Equals(stamp, _stamp)) (_stamp, _sheet) = (stamp, stamp is null ? null : PadCharacterSheet.Of(game));
            return _sheet;
        }
    }

    private string? Held => layers().Held(Layer.Id);
    // The button under the panel is no row of a list: what was open stays so.
    private string? Row() => Held is var held && held == Accept ? null : held;
    private void Focus(string id) => layers().SetFocus(Layer.Id, id);

    private PadSpellsTab OfSpells => _spells ??= new(game, spells, Row, Focus, () => layers().Filled(OfPlace), put);
    private PadSchematicsTab OfSheets => _schematics ??= new(schematics, game.Measure, () => game.Look.Text, Row, Focus);

    private PadSheetLine? At(string? focus) => Sheet?.Lines.FirstOrDefault(line => line.Id == focus);

    public IReadOnlyList<PadElement> Elements()
    {
        if (Sheet is not { } sheet) return [];
        return [.. Head(), .. frame.Parts(PartNames, _part), .. Part(sheet)];
    }

    private IEnumerable<PadElement> Part(PadCharacterSheet sheet)
    {
        var held = Held;
        var look = new PadCharacterLook(game, sheet, held);
        // In sixteen steps, so that the page is not drawn anew in every frame.
        var blink = Math.Round(16 * (.5 + .5 * Math.Cos(_clock / Blink * 2 * Math.PI))) / 16;
        // The way on of a new character stands under the panel, which ends higher then and scrolls in itself.
        var panel = finish is null ? PadCharacterLook.Panel : PadCharacterLook.Panel with { Height = PadCharacterLook.Panel.Height - AcceptHeight - Room };
        // The lines come first: the first of them has the focus of a page that opens.
        if (_part >= Spells) foreach (var element in (_part == Spells ? OfSpells.Elements(sheet, panel) : OfSheets.Elements(sheet, panel)).Concat(look.Points(blink))) yield return element;
        else
        {
            IEnumerable<PadElement> lines = _part == 0 ? look.Attributes() : look.Skills((_bought.Line, Math.Clamp(_bought.Ago / Fills, 0, 1)), line => EntryOf(line) is { } entry ? put?.PlaceOf(entry) : null);
            foreach (var element in lines.Concat(look.Points(blink)).Concat(look.Who(reached: _part == 0))) yield return element;
            if (held != Accept && look.Shown(_part) is { } line) foreach (var element in look.Tells(line, panel)) yield return element;
            else yield return new("panel", PadElementKind.Panel, panel);
        }
        if (finish is not null) yield return new(Accept, PadElementKind.Entry, AcceptBox, "Go on", 26) { Centred = true, Settled = true };
    }

    // The tabs of the pages; over another person's sheet the name between the signs that lead to the next companion.
    private IEnumerable<PadElement> Head()
    {
        if (finish is null && game.Person is null) return frame.Tabs(PadTab.Character);
        var title = new PadElement("head", PadElementKind.Title, new(Left + 200, 54, 1328, 56), game.Person?.View.Name ?? "New character", 34) { Centred = true };
        return !game.CanTurn ? [title] : [new("before", PadElementKind.Label, new(Left, 54, 68, 56)) { Button = ControllerButtons.LB }, title, new("after", PadElementKind.Label, new(1756, 54, 68, 56)) { Button = ControllerButtons.RB }];
    }

    public bool Can(string action, string? focus) => Sheet is { } sheet && action switch
    {
        Add => focus == Accept || (_part switch { Spells => PadSpellsTab.Learns(sheet, focus), Schematics => OfSheets.Learns(sheet, focus), _ => At(focus) is { More.Changed: true } }),
        TakeBack => _part switch { Spells => OfSpells.Returns(sheet, focus), Schematics => OfSheets.Returns(sheet, focus), _ => At(focus) is { Less.Changed: true } },
        Enter => _part == Spells && OfSpells.Chooses(focus) || _part == Schematics && PadSchematicsTab.Chooses(focus),
        Cast => _part == Spells && OfSpells.Casts(sheet, focus),
        End => _part == Spells && !PadSpellsTab.OnPlace(focus) && OfSpells.Ends(focus),
        EndPlace => _part == Spells && PadSpellsTab.OnPlace(focus) && OfSpells.Ends(focus),
        OfPlace => false,
        Build => _part == Schematics && OfSheets.Builds(focus),
        SpellToButton or FreeSpell => _part == Spells && put is not null && OfSpells.EntryOf(sheet, focus) is { } spell && (action == SpellToButton || put.Frees(spell)),
        // Where nothing was spent now, X is free for the skills that are used by a button.
        ToButton or Free => put is not null && finish is null && game.Hero is not null && At(focus) is { Bought: 0 } line && EntryOf(line) is { } entry && focus != _returned && (action == ToButton || put.Frees(entry)),
        Schemes => _part < Spells && sheet.Schemes is not null,
        PadPageFrame.Before or PadPageFrame.After => game.Person is null || game.CanTurn,
        _ => true,
    };

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id switch
        {
            Add when focus == Accept => "Choose", Add when _part >= Spells => "Learn \u00b7 1 point", Enter when _part == Schematics => "To its sheets", Build when !OfSheets.CanBuild(focus) => "Why not", _ => row.Text,
        };
    }

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Add when focus == Accept: finish?.Invoke(true); break;
            case Add or TakeBack when _part >= Spells: Learn(focus, action == Add); break;
            case Add or TakeBack:
                if (action == TakeBack) _returned = focus;
                if (At(focus)?.Points is not var (page, row)) break;
                game.Press(page, row, action == Add);
                if (action == Add) _bought = (focus, 0);
                break;
            case Enter when _part == Spells: if (OfSpells.Next(Elements(), PadDirection.Right, again: false) is { } spell) Focus(spell); break;
            case Enter: OfSheets.Enter(Elements()); break;
            case Cast: if (Sheet is { } cast && OfSpells.Cast(focus) is { } press) { if (PadSpellsTab.NotKept(cast, focus) is { } fresh) AskToKeep(fresh, Go); else Leave(Go); void Go() { frame.Leave(); Told(press()); } } break;
            case End or EndPlace: if (OfSpells.End(focus) is { } ended) frame.Tell($"{ended} ends"); break;
            case Build: Kept(sheet => OfSheets.NotKept(sheet, focus), () => frame.Tell(OfSheets.Build(focus))); break;
            case SpellToButton: if (Sheet is { } from && OfSpells.EntryOf(from, focus) is { } laidSpell) Kept(sheet => PadSpellsTab.NotKept(sheet, focus), () => put?.Open(laidSpell)); break;
            case FreeSpell: if (Sheet is { } of && OfSpells.EntryOf(of, focus) is { } freed) put?.Free(freed); break;
            case ToButton: if (EntryOf(At(focus)) is { } laid) put?.Open(laid, ControllerButtons.X); break;
            case Free: if (EntryOf(At(focus)) is { } lies) put?.Free(lies); break;
            case Schemes: layers().Open(_schemes ??= new("schemes", "Levelling by itself", SchemeRows, layers())); break;
            case PadPageFrame.PartBefore or PadPageFrame.PartAfter: Turn(action == PadPageFrame.PartBefore ? -1 : 1); break;
            case PadPageFrame.Before or PadPageFrame.After when game.Person is not null: game.Turn(action == PadPageFrame.After); break;
            default: Leave(() => frame.Do(action)); break;
        }
    }

    private void Turn(int step)
    {
        _part = (_parts ??= new(() => Held, Focus)).Turn(_part, step, PartNames.Length, part => part == Spells && Sheet is { } sheet ? OfSpells.First(sheet) : part == Schematics ? OfSheets.First : null);
        if (_part == Spells) OfSpells.Show();
    }

    /// <summary>The page opens at the schematics, for what led to them when they were a window of their own.</summary>
    public void ShowSchematics() { if (_part != Schematics) Turn(Schematics - _part); }

    // A point for the spell or the degree in focus, or the last one of its college or craft back.
    private void Learn(string? focus, bool spend)
    {
        if (Sheet is not { } sheet || (_part == Spells ? OfSpells.Line(sheet, focus) : OfSheets.Line(sheet, focus)) is not { Points: var (page, row) } line) return;
        var name = _part == Spells ? PadSpellsTab.NameOf(sheet, focus) : OfSheets.NameOf(focus);
        game.Press(page, row, spend);
        if (spend && name is not null && At(line.Id) is { } after && after.Bought > line.Bought) frame.Tell($"You learned {name}");
    }

    private void Told(string? refusal) { if (refusal is { Length: > 0 }) frame.Tell(refusal); }

    // What needs a point that is not kept asks for that first; the page stays open.
    private void Kept(Func<PadCharacterSheet, string?> fresh, Action go)
    {
        if (Sheet is { } sheet && fresh(sheet) is { } name) AskToKeep(name, () => { game.Keep(); go(); }); else go();
    }

    private void AskToKeep(string name, Action go) => new PadAnswersPage("points", Spent(Sheet?.Spent ?? 1), $"{name} is learned with a point that is not kept yet. Once it is kept it cannot be taken back.", layers(), ("Keep", go), ("Back", null)).Ask(1);

    private static string Spent(int points) => points == 1 ? "Keep the point you spent?" : $"Keep the {points} points you spent?";

    public bool Move(PadDirection direction, bool again)
    {
        if (_part < Spells) return false;
        var elements = Elements();
        var held = Held;
        if (finish is not null && held == Accept) { if (direction == PadDirection.Left && (_before ?? elements.FirstOrDefault(element => element.TakesFocus)?.Id) is { } back) Focus(back); return true; }
        if ((_part == Spells ? OfSpells.Next(elements, direction, again) : OfSheets.Next(elements, direction, again)) is { } to) Focus(to);
        else if (finish is not null && direction == PadDirection.Right && !again) { _before = held; Focus(Accept); }
        return true;
    }

    private static HotkeyEntry? EntryOf(PadSheetLine? line) => line?.Button is { } button ? HotkeyEntry.ForSkill(button) : null;

    public void Watch(PadFrame now, double seconds)
    {
        (_clock, _bought.Ago) = ((_clock + seconds) % Blink, _bought.Ago + seconds);
        if (Held != _returned) _returned = null;
        _schematics?.Watch(seconds);
    }

    public bool GoBack()
    {
        if (finish is null) Leave(frame.Leave);
        // The way back from the editor drops the character it made, points and all.
        else if (Sheet is { Spent: > 0 }) new PadAnswersPage("points", "Go back?", "The points you gave are lost.", layers(), ("Stay here", null), ("Go back", () => finish(false))).Ask();
        else finish(false);
        return true;
    }

    // After the sheet closes nothing can be taken back.
    private void Leave(Action go)
    {
        var leave = go;
        go = () => { _returned = null; leave(); };
        if (Sheet is not { Spent: > 0 and var spent }) { go(); return; }
        new PadAnswersPage("points", Spent(spent), "After this page nothing can be taken back.", layers(),
            ("Keep", go), ("Stay here", null), ("Take back", () => { TakeAllBack(); go(); })).Ask();
    }

    // What was bought last may hold what was bought before, so the lines are gone through until none gives way. Each step lowers one of them, so it ends.
    private void TakeAllBack()
    {
        while (Sheet?.Lines.FirstOrDefault(line => line.Less is { Changed: true }) is { Points: var (page, row) } line)
        {
            game.Press(page, row, spend: false);
            if (At(line.Id) is { } after && after.Bought >= line.Bought) return;
        }
    }

    private PadShortListPage? _schemes;

    private IReadOnlyList<PadShortListEntry> SchemeRows() => Sheet is not { Schemes: { } schemes } ? []
        : [.. schemes.Entries.Select(entry => new PadShortListEntry(new($"scheme {entry.Number}", entry.Name) { Detail = entry.Number == schemes.Scheme ? "chosen" : string.Empty, Grey = game.Person is not null }, () => game.Choose(entry.Number)))];
}
