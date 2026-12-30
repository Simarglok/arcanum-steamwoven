using System.Globalization;
using Arcanum.Input;
using Arcanum.Simulation.Technology;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the schematics asks of the game and orders it.</summary>
public interface IPadSchematicsPort
{
    /// <summary>The game's window of the schematics is open.</summary>
    bool Open { get; }
    /// <summary>All sheets of the one who builds; null while their data are not read.</summary>
    AreaSchematicsBook? Book { get; }
    /// <summary>The name of the NPC who builds, when a talk or a script opened the window for one; null: the hero builds.</summary>
    string? NpcBuilder { get; }
    string NameOf(AreaSchematicSlot slot);
    /// <summary>Presses the button of the game's window at this sheet: it builds at once or refuses.</summary>
    /// <returns>What the game says to that.</returns>
    string? Build(AreaSchematicsView sheet);
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The schematics: a part of what can be built and one for each craft, the list with the state of each sheet at the left and the sheet in focus beside it. Whether a sheet
/// can be built is the state of the game's own button (<see cref="AssemblyButton"/>); the page has no rule of its own.
/// </summary>
/// <param name="held">The element that has the focus of the page now.</param>
/// <param name="focus">Puts the focus of the page on an element.</param>
public sealed class PadSchematicsPage(IPadSchematicsPort game, PadPageFrame frame, Func<string?> held, Action<string> focus) : IPadPage
{
    public const string Build = "build", CanBeBuilt = "Can be built";
    private const string Prototype = "prototype ";
    private const int Parts = AreaSchematics.Disciplines + 1;
    private const double ListWidth = 800, PanelLeft = 96 + ListWidth + 40, Side = 32, TextTop = 88, PartsTop = 304, PartHeight = PadList.RowHeight, PartPitch = 68, FactsTop = 518, FactPitch = 38, SaysTop = 640, TextSize = 24;
    private static readonly double[] TextSizes = [28, 26, 24];
    private static readonly PadBox Panel = new(PanelLeft, PadPageFrame.Top, 1824 - PanelLeft, PadPageFrame.Bottom - PadPageFrame.Top);

    private readonly PadList[] _lists = [.. Enumerable.Range(0, Parts).Select(part => List("schematics " + part, part == 0 ? "Nothing can be built now" : "No schematic of this craft", held))];
    private readonly PadList _unread = List("schematics unread", "The schematics are not read", held);
    private readonly PadParts _parts = new(held, focus);
    private int _part;

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Schematics, parts: true, PadLayer.Row(Build, "Build it", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    /// <summary>The prototype whose picture an element names; null when it names a thing of the game.</summary>
    public static int? PrototypeOf(string picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return picture.StartsWith(Prototype, StringComparison.Ordinal) && int.TryParse(picture.AsSpan(Prototype.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (!game.Open) return [];
        var panel = new PadElement("panel", PadElementKind.Panel, Panel);
        if (game.Book is not { } book) return [.. frame.Elements(PadTab.Schematics, [], 0), .. _unread.Elements([]), panel];
        AreaSchematicsView[] sheets = [.. book.Sheets.Where(sheet => _part == 0 ? sheet.Button == AssemblyButton.CanAssemble : sheet.Discipline == _part - 1)];
        var rows = _lists[_part].Elements([.. sheets.Select(sheet => new PadListRow(IdOf(sheet), sheet.Name)
        {
            Detail = $"{Origin(sheet)}, {State(sheet)}", Grey = sheet.Button != AssemblyButton.CanAssemble, Picture = PictureOf(sheet.Product),
        })]);
        var elements = new List<PadElement>([.. frame.Elements(PadTab.Schematics, [CanBeBuilt, .. book.Disciplines], _part), .. rows, panel]);
        if ((sheets.FirstOrDefault(sheet => IdOf(sheet) == _lists[_part].Chosen) ?? sheets.FirstOrDefault()) is { } open) elements.AddRange(Open(book, open));
        return elements;
    }

    // A sheet that cannot be built takes A too: the button of the game then says why.
    public bool Can(string action, string? focus) => game.Open && (action != Build || Find(focus) is not null);

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id == Build && Find(focus) is { Button: not AssemblyButton.CanAssemble } ? "Why not" : row.Text;
    }

    public void Do(string action, string? focus)
    {
        if (frame.Do(action)) return;
        if (action != Build) _part = _parts.Turn(_part, action == PadPageFrame.PartBefore ? -1 : 1, Parts);
        else if (Find(focus) is { } sheet) frame.Tell(game.Build(sheet) ?? string.Empty);
    }

    public bool GoBack() { frame.Leave(); return true; }

    // The sheet: what it says, its two parts and what comes out, the skill, who builds, and what the game says to it.
    private IEnumerable<PadElement> Open(AreaSchematicsBook book, AreaSchematicsView sheet)
    {
        var (left, width, top) = (Panel.X + Side, Panel.Width - 2 * Side, Panel.Y);
        yield return new("open title", PadElementKind.Title, new(left, top + 24, width, 48), sheet.Name, 34) { Detail = sheet.DisciplineName };
        var height = PartsTop - TextTop - 12;
        var size = TextSizes.FirstOrDefault(size => PadPicture.TextHeight(sheet.Description, width, size, false, game.Measure) <= height, TextSizes[^1]);
        yield return new("open text", PadElementKind.Reading, new(left, top + TextTop, width, height), sheet.Description, size);

        var npc = game.NpcBuilder;
        AreaSchematicSlot[] needed = [.. new[] { sheet.Component1, sheet.Component2 }.OfType<AreaSchematicSlot>()];
        for (var i = 0; i < needed.Length; i++)
            yield return Thing("part " + (i + 1) + " needed", i, needed[i], needed[i].Found ? $"in the bag: {needed[i].Held}" : needed[i].Held > 0 ? $"missing, only {needed[i].Held} in the bag" : "missing", needed[i].Found ? null : PadPicture.Red);
        if (sheet.Product is { } product) yield return Thing("comes out", 2, product, sheet.Quantity > 1 ? $"comes out, {sheet.Quantity} of them" : "comes out", null);

        // A part of technology asks for as much skill in its own craft as its complexity is.
        var skills = needed.Where(slot => slot.Complexity < 0 && slot.Discipline is >= 0 and < AreaSchematics.Disciplines).GroupBy(slot => slot.Discipline).ToArray();
        var fact = 0;
        foreach (var skill in skills)
        {
            var (needs, has) = (skill.Max(slot => -(long)slot.Complexity), book.Expertise[skill.Key]);
            yield return Fact("Skill in " + book.Disciplines[skill.Key], $"{has}, needs {needs}", has < needs ? PadPicture.Red : null);
        }
        // Data that name no craft of the game: its button calls the skill too low then.
        if (skills.Length == 0) yield return needed.All(slot => slot.ExpertiseOk) ? Fact("Skill", "none needed", null) : Fact("Skill", "too low", PadPicture.Red);
        yield return Fact("Who builds it", npc ?? "You", null);
        yield return new("open says", PadElementKind.Label, new(left, top + SaysTop, width, 80), sheet.Button == AssemblyButton.CanAssemble ? CanBeBuilt : sheet.ButtonText is { Length: > 0 } why ? why : State(sheet), TextSize) { Ink = sheet.Button == AssemblyButton.CanAssemble ? PadPicture.Green : PadPicture.Red };

        PadElement Thing(string id, int at, AreaSchematicSlot slot, string detail, PadColour? ink) =>
            new(id, PadElementKind.Label, new(left, top + PartsTop + at * PartPitch, width, PartHeight), game.NameOf(slot), TextSize) { Detail = detail, Ink = ink, Picture = PictureOf(slot) };
        PadElement Fact(string name, string value, PadColour? ink) =>
            new($"fact {fact}", PadElementKind.Label, new(left, top + FactsTop + fact++ * FactPitch, width, 34), name, TextSize) { Detail = value, Ink = ink };
    }

    private AreaSchematicsView? Find(string? id) => id is null ? null : game.Book?.Sheets.FirstOrDefault(sheet => IdOf(sheet) == id);

    private static PadList List(string name, string empty, Func<string?> held) => new(name, new(96, PadPageFrame.Top, ListWidth, PadPageFrame.Bottom - PadPageFrame.Top), empty, held);
    private static string IdOf(AreaSchematicsView sheet) => $"{sheet.Tab} {sheet.Record}";
    private static string PictureOf(AreaSchematicSlot? slot) => slot is { Prototype: > 0 } ? Prototype + slot.Prototype.ToString(CultureInfo.InvariantCulture) : string.Empty;
    private static string Origin(AreaSchematicsView sheet) => sheet.Tab == AreaSchematicTab.Learned ? "learned" : "found";
    private static string State(AreaSchematicsView sheet) => sheet.Button switch { AssemblyButton.CanAssemble => "can be built", AssemblyButton.ItemMissing => "part missing", _ => "skill too low" };
}
