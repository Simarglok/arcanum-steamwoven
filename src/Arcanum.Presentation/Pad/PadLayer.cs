using Arcanum.Input;
using GamepadLab.Core;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// One layer of the pad's interface, as data: its rows (button, word, action), its first focus and what it does to the world. Of two rows on one button the
/// first that can act now takes the press, so a row for a special case stands before the usual one. The behaviour of the actions is in its
/// <see cref="IPadPage"/>.
/// </summary>
public sealed class PadLayer
{
    /// <summary>The action of B on every layer but the lowest: one step back. A layer without such a row gets the usual one.</summary>
    public const string Back = "back";
    /// <summary>The action of the Menu button on every layer that lets it through (<see cref="MenuActs"/>). No prompt names it.</summary>
    public const string Menu = "menu";
    /// <summary>The id of the lowest layer: the world and what the hero can do in it.</summary>
    public const string World = "world";

    /// <summary>The seconds of a hold for what must not happen by accident or is seldom meant: the end of a turn with points left, the bag put in order (docs/ui/console-interface/rules.md, holds).</summary>
    public const double LongHold = 1;

    public PadLayer(string id, params IReadOnlyList<PromptEntry> rows)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(rows);
        Id = id;
        Rows = new PromptBindings(id == World || rows.Any(row => row.Id == Back) ? rows : [.. rows, Row(Back, "Back", ControllerButtons.B)]);
        if (Rows.Entries.FirstOrDefault(row => !row.HasPadInput) is { } none) throw new ArgumentException($"the row '{none.Id}' of the layer '{id}' has no button", nameof(rows));
        if (Rows.Entries.GroupBy(row => row.Id, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1) is { } twice)
            throw new ArgumentException($"the layer '{id}' has two rows '{twice.Key}'", nameof(rows));
    }

    public string Id { get; }
    public PromptBindings Rows { get; }

    /// <summary>The element that has the focus when the layer opens for the first time; null: the first one that takes it.</summary>
    public string? FirstFocus { get; init; }
    /// <summary>The layer hides the world and the original's strips behind it.</summary>
    public bool CoversWorld { get; init; }
    /// <summary>Real time stands still while the layer is open, as the option Pad Pause allows. What lies behind it is shaded.</summary>
    public bool StopsWorld { get; init; }
    /// <summary>The values of the hero stand at the edges of the world behind this screen (<see cref="PadHud"/>) and the original's strips do not.</summary>
    public bool ShowsHud { get; init; }
    /// <summary>The left stick moves the focus as the D-pad does. Off where the stick walks or moves a mark.</summary>
    public bool StickMovesFocus { get; init; } = true;
    /// <summary>This screen has no layer of its own yet: the original's picture stays, with the focus it gives the pad, and gets the presses as before.</summary>
    public bool OriginalWindow { get; init; }

    /// <summary>The prompts stand over everything the game draws, a movie too.</summary>
    public bool Topmost { get; init; }

    /// <summary>The Menu button opens the game menu here, or closes it. Off where the game waits for an answer.</summary>
    public bool MenuActs { get; init; } = true;

    /// <summary>The rows whose buttons have their sign on the page itself, such as LB and RB at the tabs. No prompt names them.</summary>
    public IReadOnlyCollection<string> Unnamed { get; init; } = [];

    /// <summary>A row of a layer.</summary>
    public static PromptEntry Row(string id, string text, ControllerButtons button, string? heldId = null, string? heldText = null) =>
        new(id, PromptContext.Modal, text, button, HeldId: heldId, HeldText: heldText);

    /// <summary>A row of a layer on a trigger.</summary>
    public static PromptEntry Row(string id, string text, PromptTrigger trigger, bool hold = false) => new(id, PromptContext.Modal, text, Trigger: trigger, Hold: hold);
}

/// <summary>A place on the screen, in units of 1920 × 1080.</summary>
public readonly record struct PadBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double CentreX => X + Width / 2;
    public double CentreY => Y + Height / 2;

    /// <summary>The box that holds all of these.</summary>
    public static PadBox Around(IReadOnlyList<PadBox> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (boxes.Count == 0) return default;
        var (x, y) = (boxes.Min(box => box.X), boxes.Min(box => box.Y));
        return new(x, y, boxes.Max(box => box.Right) - x, boxes.Max(box => box.Bottom) - y);
    }
}

/// <summary>What an element is, a ring being the mark on the ground around a thing in the world and a ground a part of the ground itself, one cell or a square of them, a land a part of the original's map, a line one from the corner of the box to the opposite one (its sizes may be negative), a spot a mark on the map; the sizes of its text go by it (docs/ui/console-interface/rules.md).</summary>
public enum PadElementKind
{
    Panel, Label, Entry, Reading, Title, Scroll, Gauge, Ring, Ground, Land, Line, Spot, Cursor,
    /// <summary>A thing by its own picture, as large as the box allows: its count in the lower corner (<see cref="PadElement.Text"/>), the name of its place above it (<see cref="PadElement.Detail"/>).
    /// <see cref="PadElement.Ink"/> tints the picture; grey: dim.</summary>
    Thing,
    /// <summary>The empty cells things lie on (<see cref="PadElement.Cells"/>).</summary>
    Grid,
    /// <summary>A picture alone, as large as its box, in a thin frame of <see cref="PadElement.Colour"/>.</summary>
    Face,
    /// <summary>A box in one colour (<see cref="PadElement.Colour"/>).</summary>
    Block,
    /// <summary>The clock of a day without its words (<see cref="PadElement.Dial"/>).</summary>
    Dial,
    /// <summary>A picture alone, as large as its box allows, without a ground or a frame; grey: dim.</summary>
    Picture,
    /// <summary>A picture alone, as large as its box allows, on what lies under it.</summary>
    Art,
}

/// <summary>What stands at the left end of an entry instead of a picture: the mark of a group of rows that is open or folded, or a box that is ticked or not.</summary>
public enum PadHead { None, Open, Folded, Off, On }

/// <summary>What a finger on an element does where that is neither the focus and A nor the button whose sign it shows: one of the three.</summary>
/// <param name="Element">The finger is on this element of the layer, whose mark or name it touched.</param>
/// <param name="Action">An action of the page, given with the touched element in place of the focus.</param>
/// <param name="Button">This button, or <paramref name="Trigger"/>, so many <paramref name="Times"/>.</param>
public sealed record PadTap(string? Element = null, string? Action = null, ControllerButtons Button = ControllerButtons.None, PromptTrigger Trigger = PromptTrigger.None, int Times = 1);

/// <summary>What became of a finger on a place that no element takes.</summary>
public enum PadTouched
{
    /// <summary>The page has nothing there.</summary>
    Nothing,
    /// <summary>Something is chosen now, and nothing was ordered.</summary>
    Chose,
    /// <summary>An order was given.</summary>
    Did,
}

/// <summary>
/// One element of a layer. The canvas draws this list, the focus walks over it and the size check measures it, so the three never differ. Elements of one
/// <paramref name="List"/> hand the focus to each other when one goes.
/// </summary>
/// <param name="TextSize">The height of the text in units of 1920 × 1080; 0 without text.</param>
public sealed record PadElement(string Id, PadElementKind Kind, PadBox Box, string Text = "", double TextSize = 0, string? List = null)
{
    public bool TakesFocus { get; init; } = Kind == PadElementKind.Entry;
    /// <summary>The element cannot act now. It still takes the focus, so the player can read why.</summary>
    public bool Grey { get; init; }

    /// <summary>It is drawn as strongly as what fades away on its canvas (<see cref="PadMark.Fades"/>).</summary>
    public bool Fades { get; init; }

    /// <summary>How strongly all of it is drawn, 0 to 1, while it opens or changes.</summary>
    public double Strength { get; init; } = 1;
    /// <summary>It stands on a plate of its page also where that moves under it, and never gets one of its own.</summary>
    public bool OnPlate { get; init; }

    /// <summary>A second text at the right edge: a price, a number, a key word.</summary>
    public string Detail { get; init; } = string.Empty;
    /// <summary>The size of the second text where it only adds to the first: it is never heavy then. 0: it is as large and as heavy as the first.</summary>
    public double DetailSize { get; init; }
    /// <summary>The button whose sign stands before the text, such as LB at a row of tabs or A at a thing in the world.</summary>
    public ControllerButtons Button { get; init; }
    /// <summary>The same for a trigger.</summary>
    public PromptTrigger Trigger { get; init; }
    /// <summary>The text stands in the middle of the box, not at its left edge.</summary>
    public bool Centred { get; init; }
    /// <summary>The element is out of sight, further along its list. The focus can go there, and the list then moves it into sight.</summary>
    public bool Hidden { get; init; }
    /// <summary>The colour of the text where it tells something; a word beside it tells the same. In focus the text is dark, whatever its colour.</summary>
    public PadColour? Ink { get; init; }
    /// <summary>A line goes through the text.</summary>
    public bool Struck { get; init; }
    /// <summary>The element stays marked while the focus is elsewhere: the tab that is open, the row chosen in the other list.</summary>
    public bool Marked { get; init; }
    /// <summary>The thing whose own picture stands before the text; empty: room for a picture is kept, null: none.</summary>
    public string? Picture { get; init; }
    /// <summary>The picture is a square, as that of a spell or a skill: it stands at the head of the row as far from its upper, lower and left edge, wholly inside the line of the focus, and has a very soft edge (<see cref="PadPicture.Seat"/>).</summary>
    public bool Square { get; init; }
    /// <summary>The picture of a thing stands at the head of the row in a place so many units wide, as far from the upper, lower and left edge as a square one; 0: in the usual place.</summary>
    public double Seat { get; init; }
    /// <summary>The picture is drawn at its own size, so many units for one of its pixels, where its box has the room; 0: as large as the box allows.</summary>
    public double Natural { get; init; }
    /// <summary>The picture is only the shape of what could lie there.</summary>
    public bool Faint { get; init; }
    /// <summary>The text grows no further than its place allows, and the place does not grow: a number in its field.</summary>
    public bool FitsPlace { get; init; }
    /// <summary>What stands before the text in place of a picture.</summary>
    public PadHead Head { get; init; }
    /// <summary>The picture fills the left end of the box and the sign of the button stands on a corner of it, as on a slot. The room of the picture is kept without one.</summary>
    public bool SignOnPicture { get; init; }
    /// <summary>How many columns and rows a <see cref="PadElementKind.Grid"/> has.</summary>
    public (int Columns, int Rows) Cells { get; init; }
    /// <summary>Where all of the grid would stand, when its box is only the part in sight; null: all of it is.</summary>
    public PadBox? WholeGrid { get; init; }
    /// <summary>The part of a <see cref="PadElementKind.Scroll"/> that is in sight.</summary>
    public PadBox Thumb { get; init; }
    /// <summary>The part of the map a <see cref="PadElementKind.Land"/> shows, in pixels of the original's picture.</summary>
    public PadBox Source { get; init; }
    /// <summary>The spot is the hero's mark, a wedge that points down here: the place on the x axis.</summary>
    public double? Tail { get; init; }

    /// <summary>How full a gauge is, 0 to 1, and in which colour; of an entry how far its held button is.</summary>
    public double Part { get; init; }
    public PadColour Colour { get; init; }

    /// <summary>How much larger than usual its text is (<see cref="PadLook.Text"/>); the letters of its sign and the name of its place go with it.</summary>
    public double Larger { get; init; } = 1;
    /// <summary>The second text stands under the first, since both do not fit in one line.</summary>
    public bool DetailBelow { get; init; }
    /// <summary>A quiet text in smaller letters under the heavy one of a plate, which then stands at its top, as the hour a rest ends under its length (<see cref="PadPlateText"/>).</summary>
    public string Under { get; init; } = string.Empty;
    public double UnderSize { get; init; }
    /// <summary>What a <see cref="PadElementKind.Dial"/> shows.</summary>
    public PadDial Dial { get; init; }
    /// <summary>The line of names it is one of, such as the tabs, which share their width.</summary>
    public string? Strip { get; init; }
    /// <summary>What it is where elements that are drawn alike mean different things, by the names of the style of the kit (docs/ui/console-interface/look.md, parts for every element).</summary>
    public string? Role { get; init; }
    /// <summary>The text is heavy though it is no title, as the day over an entry of the logbook.</summary>
    public bool Strong { get; init; }
    internal bool Heavy => Strong || Kind == PadElementKind.Title || Marked || Role is "heading" or "speaker" || Head is PadHead.Open or PadHead.Folded || Firm;
    /// <summary>The words of the bars and of the turn, read at a glance on a small screen: a weight between the two others, as in the accepted prototype. They are measured as heavy, so they fit.</summary>
    internal bool Firm => Role == "value";

    /// <summary>The page has given it its place at every size of the text: nothing moves or scrolls it, and its text is as large as its box allows (<see cref="PadGrowth.Sized"/>).</summary>
    public bool Settled { get; init; }
    /// <summary>It lies on this element, such as the bar in a row, and is drawn over it in focus too.</summary>
    public string? On { get; init; }
    /// <summary>How much higher than the middle of its box the text stands, over what lies in the lower part.</summary>
    public double Lift { get; init; }
    /// <summary>How far its texts stay from its sides; null: as far as on every plate.</summary>
    public double? Inset { get; init; }
    /// <summary>The second text is a value: heavy, in this colour. The first one keeps its own ink when the element is marked.</summary>
    public PadColour? ValueInk { get; init; }
    /// <summary>What the second text becomes with one point more: it stands behind an arrow.</summary>
    public string? Then { get; init; }
    /// <summary>How far its part is turned around the middle of its lower edge, in degrees.</summary>
    public double Turn { get; init; }

    /// <summary>What a finger does here; null: the focus and A on what takes the focus, else the button whose sign stands here.</summary>
    public PadTap? Tap { get; init; }

    /// <summary>The neighbours by name, where the nearest one by place would be wrong.</summary>
    public string? Up { get; init; }
    public string? Down { get; init; }
    public string? Left { get; init; }
    public string? Right { get; init; }

    public string? Neighbour(PadDirection direction) => direction switch
    {
        PadDirection.Up => Up, PadDirection.Down => Down, PadDirection.Left => Left, PadDirection.Right => Right, _ => null
    };
}

/// <summary>
/// What one screen shows and what its buttons do. A page asks and orders the game through a port of its own; it never opens or closes a layer of another
/// page. Everything is asked anew in each frame, so a page keeps no copy of the game.
/// </summary>
public interface IPadPage
{
    PadLayer Layer { get; }

    IReadOnlyList<PadElement> Elements();

    /// <summary>Whether the action does something now. A row that cannot act is neither shown nor pressed.</summary>
    /// <param name="action">The id of a row, or its held action.</param>
    bool Can(string action, string? focus);

    void Do(string action, string? focus);

    /// <summary>The action is meant to be given in quick succession, such as a letter that is typed: the next A counts at once. Any other one is followed by <see cref="PadStack.QuietAfterA"/>.</summary>
    bool Quick(string action, string? focus) => false;

    /// <summary>The page came on top: it opened, or what lay over it is gone.</summary>
    void OnTop() { }

    /// <summary>The word of a row now; the layer's own unless the action changes with the focus.</summary>
    string Word(PromptEntry row, string? focus) => row.Text;

    /// <summary>A direction of the D-pad or the stick: true when the page took it itself, such as a menu of the original's that keeps its own focus. Otherwise the
    /// focus of the layer moves.</summary>
    /// <param name="again">The direction is held and repeats.</param>
    bool Move(PadDirection direction, bool again) => false;

    /// <summary>The pad in this state, before its presses act, for a page that lasts as long as a button is held.</summary>
    void Watch(PadFrame frame, double seconds) { }

    /// <summary>The left stick in this state of the pad, on a layer whose focus it does not move (<see cref="PadLayer.StickMovesFocus"/>), for a page that moves something finer with it.</summary>
    void Stick(Vec2 stick, double seconds) { }

    /// <summary>A finger let go of a place on the screen, in units of 1920 × 1080, where neither an element nor a prompt stands (<see cref="PadTouch"/>).</summary>
    PadTouched Touch(double x, double y) => PadTouched.Nothing;

    /// <summary>Which of its windows a page shows that stands for several, so that a double tap ends with the window it began in; null for one.</summary>
    object? Window => null;

    /// <summary>Where the prompts stand, in the middle of this box, when their usual line lies over something of the window the page stands for; null: in that line.</summary>
    PadBox? LineRoom(PadBox line) => null;

    /// <summary>The page makes room for larger text itself, as what stands at a place in the world does; every other one is laid out anew by the layers (<see cref="PadGrowth"/>).</summary>
    bool FitsText => false;

    /// <summary>What the right stick does now, told before the prompts; null: nothing that has to be told.</summary>
    string? StickWord => null;

    /// <summary>B was pressed: true when the page went back by itself (closed its window, asked first). Otherwise the stack takes the layer away.</summary>
    bool GoBack() => false;
}
