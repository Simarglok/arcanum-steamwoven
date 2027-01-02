using System.Globalization;
using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Technology;

namespace Arcanum.Presentation.Pad;

/// <summary>What the schematics ask of the game and order it.</summary>
public interface IPadSchematicsPort
{
    /// <summary>All sheets of the one who builds, and those a degree would teach; null while their data are not read.</summary>
    AreaSchematicsBook? Book { get; }
    /// <summary>Something can be built here; else the sheets are only told, or learned.</summary>
    bool Builds { get; }
    string NameOf(AreaSchematicSlot slot);
    /// <summary>Presses the button of the game's window at this sheet: it builds at once or refuses.</summary>
    /// <returns>What the game says to that.</returns>
    string? Build(AreaSchematicsView sheet);
}

/// <summary>
/// The schematics, as the tab of the page Character and for an NPC who builds: at the left what can be built now, the eight crafts and the found sheets, beside them what each degree teaches, at the right the sheet in focus with the game's own drawing. Whether a sheet
/// can be built is the state of the game's own button (<see cref="AssemblyButton"/>); there is no rule here.
/// </summary>
/// <param name="held">The element that has the focus of the page now.</param>
/// <param name="focus">Puts the focus of the page on an element.</param>
public sealed class PadSchematicsTab(IPadSchematicsPort game, PadMeasure measure, Func<double> text, Func<string?> held, Action<string> focus)
{
    public const string Ready = "schematics ready", Found = "schematics found";
    private const string Craft = "craft ", Sheet = "sheet ", OfFound = "found ", Column = "crafts", List = "schematics";

    private PadList? _column, _list;
    private string _at = Ready;
    private string? _seen;
    // The sheet that was built last and how long ago: its two parts go into the thing.
    private (string? Sheet, double Ago) _built;
    private const double Joins = .26;
    // The seven degrees of a craft fill the list; under it stands what the sheet in focus says, whose installed texts have up to eight lines in the panel, more than it has room for beside the drawing.
    private const double ListBottom = PadChoiceColumn.Top + TechDegreeRules.MaxDegree * (PadList.RowHeight + PadList.Gap) - PadList.Gap, Says = 24;

    private static int? Number(string? id, string kind) => id is not null && id.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(id.AsSpan(kind.Length), CultureInfo.InvariantCulture, out var number) ? number : null;

    private static string PictureOf(AreaSchematicSlot? slot) => slot is { Prototype: > 0 } ? PadArt.Prototype(slot.Prototype) : string.Empty;

    private static string IdOf(AreaSchematicsView sheet) => sheet.Tab == AreaSchematicTab.Found ? OfFound + sheet.Record.ToString(CultureInfo.InvariantCulture) : Sheet + (sheet.Discipline * TechDegreeRules.MaxDegree + sheet.Page).ToString(CultureInfo.InvariantCulture);
    private static string LineOf(int craft) => Craft + craft.ToString(CultureInfo.InvariantCulture);

    private static AreaSchematicsView? Find(AreaSchematicsBook? book, string? id) => id is null ? null : Number(id, OfFound) is not null ? book?.Sheets.FirstOrDefault(sheet => IdOf(sheet) == id) : Number(id, Sheet) is not null ? book?.Taught.FirstOrDefault(sheet => IdOf(sheet) == id) : null;

    private static bool Learned(AreaSchematicsBook book, AreaSchematicsView sheet) => sheet.Tab == AreaSchematicTab.Found || sheet.Page < book.Degrees[sheet.Discipline];
    private static bool IsNext(AreaSchematicsBook book, AreaSchematicsView sheet) => sheet.Tab == AreaSchematicTab.Learned && sheet.Page == book.Degrees[sheet.Discipline];
    // The point for its degree is not kept yet.
    private static bool Fresh(AreaSchematicsBook book, PadCharacterSheet? points, AreaSchematicsView sheet) => sheet.Tab == AreaSchematicTab.Learned && Learned(book, sheet) && sheet.Page >= book.Degrees[sheet.Discipline] - (points?.Line(LineOf(sheet.Discipline)).Bought ?? 0);

    // The skill in a craft that the parts of a sheet ask for: a part of technology asks for as much in its own craft as its complexity is.
    private static (int Craft, long Needs)[] Skills(AreaSchematicsView sheet) =>
        [.. Parts(sheet).Where(slot => slot.Complexity < 0 && slot.Discipline is >= 0 and < AreaSchematics.Disciplines).GroupBy(slot => slot.Discipline).Select(craft => (craft.Key, craft.Max(slot => -(long)slot.Complexity)))];
    private static AreaSchematicSlot[] Parts(AreaSchematicsView sheet) => [.. new[] { sheet.Component1, sheet.Component2 }.OfType<AreaSchematicSlot>()];

    /// <summary>The line of the sheet the focus is about: that of a craft, also from one of its degrees.</summary>
    public PadSheetLine? Line(PadCharacterSheet points, string? id) => Number(id, Craft) is not null ? points.Line(id!) : Find(game.Book, id) is { Tab: AreaSchematicTab.Learned } sheet ? points.Line(LineOf(sheet.Discipline)) : null;

    /// <param name="points">The sheet of the character whose points teach a degree; null for an NPC who builds.</param>
    public IEnumerable<PadElement> Elements(PadCharacterSheet? points, PadBox panel)
    {
        var now = held();
        if (now != _seen && Chooses(now)) _at = now!;
        _seen = now;
        if (!game.Builds && _at is Ready or Found) _at = First;
        _column ??= PadChoiceColumn.Column(Column, points is not null, PadPageFrame.Bottom, () => Chooses(held()) ? held() : _at);
        _list ??= PadChoiceColumn.Rows(List, ListBottom, "Nothing can be built now", held);
        if (game.Book is not { } book) return [.. PadChoiceColumn.Settled(_list.Elements([], "The schematics are not read"), null, now), new("panel", PadElementKind.Panel, panel)];
        var elements = new List<PadElement>(PadChoiceColumn.Settled(_column.Elements(Roomy(Choices(book, points), PadChoiceColumn.LeftWidth, PadChoiceColumn.RowHeight)), _at, now));
        var shown = _at == Ready ? book.Sheets.Where(sheet => sheet.Button == AssemblyButton.CanAssemble) : _at == Found ? book.Sheets.Where(sheet => sheet.Tab == AreaSchematicTab.Found) : book.Taught.Where(sheet => sheet.Discipline == Number(_at, Craft));
        elements.AddRange(PadChoiceColumn.Settled(_list.Elements(Roomy(shown.Select(sheet => Row(book, points, sheet)), PadChoiceColumn.ListWidth, PadList.RowHeight), _at == Found ? "No sheet is found yet" : null), null, now));
        var story = new PadStory(panel, measure, text());
        if (Find(book, now) is { } open)
        {
            OfSheet(story, book, points, open);
            var under = elements.Where(element => element is { List: List, Hidden: false }).Max(element => element.Box.Bottom) + 20;
            if (open.Description.Length > 0) elements.Add(new("text", PadElementKind.Reading, new(PadChoiceColumn.ListLeft + 4, under, PadChoiceColumn.ListWidth - 8, PadPageFrame.Bottom - under), open.Description, Says) { Ink = PadPicture.Dim });
        }
        else OfChoice(story, book, points);
        elements.AddRange(story.Elements);
        return elements;
    }

    private IReadOnlyList<PadListRow> Roomy(IEnumerable<PadListRow> rows, double width, double usual) => PadChoiceColumn.Roomy(rows, width, usual, text(), measure);

    private IEnumerable<PadListRow> Choices(AreaSchematicsBook book, PadCharacterSheet? points)
    {
        if (game.Builds) yield return new(Ready, "Can be built") { Detail = $"{book.Sheets.Count(sheet => sheet.Button == AssemblyButton.CanAssemble)}" };
        for (var craft = 0; craft < book.Disciplines.Count; craft++)
            yield return new(LineOf(craft), book.Disciplines[craft])
            {
                Detail = $"{book.Degrees[craft]} of {TechDegreeRules.MaxDegree}", Picture = PadArt.Craft(craft), Square = true, Round = true, Grey = book.Degrees[craft] == 0, ValueInk = points?.Line(LineOf(craft)).Bought > 0 ? PadPicture.Taken : null,
            };
        if (game.Builds && book.Sheets.Count(sheet => sheet.Tab == AreaSchematicTab.Found) is var found) yield return new(Found, "Found sheets") { Detail = $"{found}", Picture = PadArt.Prototype(FoundSheet), Square = true, Round = true, Grey = found == 0 };
    }

    /// <summary>The prototype of a written schematic, whose picture stands for the found ones.</summary>
    public const int FoundSheet = 14093;

    private PadListRow Row(AreaSchematicsBook book, PadCharacterSheet? points, AreaSchematicsView sheet)
    {
        var (says, ink) = State(book, points, sheet);
        return new(IdOf(sheet), sheet.Tab == AreaSchematicTab.Found || _at == Ready ? sheet.Name : string.Create(CultureInfo.InvariantCulture, $"{sheet.Page + 1}. {sheet.Name}"))
            { Picture = PictureOf(sheet.Product), Square = true, Round = true, Grey = !Learned(book, sheet), Detail = says, ValueInk = ink };
    }

    private (string Says, PadColour? Ink) State(AreaSchematicsBook book, PadCharacterSheet? points, AreaSchematicsView sheet)
    {
        if (!Learned(book, sheet))
        {
            var least = AutoLevelRules.DegreeMinimumIntelligence(sheet.Page + 1);
            return !IsNext(book, sheet) || points?.Line(LineOf(sheet.Discipline)).More is not { } more ? ($"{points?.Called(CharacterStat.Intelligence) ?? "Intelligence"} {least}", null)
                : more.Changed ? ("Learn · 1 point", PadPicture.Green) : (points.Now(CharacterStat.Intelligence) < least ? $"needs {points.Called(CharacterStat.Intelligence)} {least}" : more.Status == PointChangeStatus.NotEnoughPoints ? "no points left" : "cannot be learned now", PadPicture.Red);
        }
        if (!game.Builds) return Fresh(book, points, sheet) ? ("not kept", PadPicture.Taken) : ("known", null);
        return sheet.Button switch
        {
            AssemblyButton.CanAssemble => (sheet.Quantity > 1 ? $"gives {sheet.Quantity}" : "ready", Fresh(book, points, sheet) ? PadPicture.Taken : PadPicture.Green),
            AssemblyButton.ItemMissing => (Parts(sheet).Count(part => !part.Found) > 1 ? "parts missing" : "part missing", PadPicture.Red),
            _ => ("skill too low", PadPicture.Red),
        };
    }

    // ---- the panel

    private static PadElement Sign(string picture) => new("sign", PadElementKind.Label, default) { Picture = picture, Square = true, Round = true };

    private void OfChoice(PadStory story, AreaSchematicsBook book, PadCharacterSheet? points)
    {
        if (_at == Ready)
        {
            story.Head(null, "Can be built", "From what lies in the bag");
            story.Read(points is null ? "Every sheet that is known and has both its parts." : "Every sheet you know and have both parts for. What you can still learn stands in its craft.");
            return;
        }
        if (_at == Found)
        {
            var found = book.Sheets.Count(sheet => sheet.Tab == AreaSchematicTab.Found);
            story.Head(Sign(PadArt.Prototype(FoundSheet)), "Found sheets", found == 1 ? "One of them" : $"{found} of them");
            story.Read("Sheets that somebody else has drawn. They cost no point, but their parts ask for skill in a craft.");
            return;
        }
        var craft = Number(_at, Craft)!.Value;
        var (degree, line) = (book.Degrees[craft], points?.Line(LineOf(craft)));
        var bought = line?.Bought ?? 0;
        story.Head(Sign(PadArt.Craft(craft)), book.Disciplines[craft], $"Craft, degree {degree} of {TechDegreeRules.MaxDegree}");
        story.Steps(TechDegreeRules.MaxDegree, degree - bought, bought);
        if (line is not null) story.Read(line.Text);
        PadSheetNote[] notes = [.. line?.Facts ?? [], .. line?.More is { Changed: true } && book.Taught.FirstOrDefault(sheet => sheet.Discipline == craft && sheet.Page == degree) is { } next ? [new PadSheetNote($"{next.Name} can be learned now", Ink: PadPicture.Green, Strong: true)] : Array.Empty<PadSheetNote>()];
        story.Names(book.Taught.Where(sheet => sheet.Discipline == craft).Select(sheet => (sheet.Name, sheet.Page >= degree ? $"{points?.Called(CharacterStat.Intelligence) ?? "Intelligence"} {AutoLevelRules.DegreeMinimumIntelligence(sheet.Page + 1)}" : sheet.Page >= degree - bought ? "not kept" : "known",
            sheet.Page < degree, sheet.Page < degree && sheet.Page >= degree - bought ? PadPicture.Taken : (PadColour?)null)));
        story.Notes(notes);
    }

    // The drawing as ink on ruled paper, and under it the two parts and what comes out.
    private void OfSheet(PadStory story, AreaSchematicsBook book, PadCharacterSheet? points, AreaSchematicsView sheet)
    {
        const double between = 34, tile = 92, small = 22, least = 130, most = 1.5;
        story.Head(Sign(PadArt.Craft(sheet.Discipline)), sheet.Name, $"{book.Disciplines[sheet.Discipline]}, {(sheet.Tab == AreaSchematicTab.Found ? "found" : $"degree {sheet.Page + 1} of {TechDegreeRules.MaxDegree}")}");
        var (one, parts, larger) = ((story.Width - 2 * between) / 3, Parts(sheet), text());
        var things = new List<(AreaSchematicSlot Slot, string Name, string Says, bool Lacks)>(parts.Select(part => (part, game.NameOf(part), !game.Builds ? "" : part.Found ? $"in the bag: {part.Held}" : part.Held > 0 ? $"only {part.Held}" : "missing", game.Builds && !part.Found)));
        if (sheet.Product is { } product) things.Add((product, game.NameOf(product), sheet.Quantity > 1 ? $"gives {sheet.Quantity}" : "comes out", false));
        var (wide, line) = (one + between - 8, small * PadPicture.LinePitch);
        var deep = things.Select(thing => PadPicture.Lines(thing.Name, wide, small, true, 3, measure).Count).DefaultIfEmpty(1).Max();
        PadSheetNote[] skills = [.. Skills(sheet).Select(skill => new PadSheetNote($"Skill in {book.Disciplines[skill.Craft]}", $"{book.Expertise[skill.Craft]}, needs {skill.Needs}", Ink: book.Expertise[skill.Craft] < skill.Needs ? PadPicture.Red : null))];
        PadSheetNote[] verdict = [.. skills, Verdict(book, points, sheet)];
        // What the words need, which grow with the text; the paper has the rest.
        var words = verdict.Sum(note => note.Detail.Length > 0 ? 44 : story.HeightOf(note.Text, strong: true)) + (deep + 1) * line + 16;
        var high = Math.Floor(Math.Clamp(story.Left - tile - 34 - larger * words, least, story.Width / most));
        story.Add(new("drawing", PadElementKind.Art, new(story.X, story.Y, story.Width, high)) { Picture = PadArt.Drawing(sheet.RecordArt, story.Width, high) });
        story.Y += high + 14;
        var joined = _built.Sheet == IdOf(sheet) ? Math.Clamp(_built.Ago / Joins, 0, 1) : 1;
        for (var i = 0; i < things.Count; i++)
        {
            var (thing, x) = (things[i], story.X + i * (one + between));
            story.Add(new($"piece {i + 1}", PadElementKind.Thing, new(x, story.Y, one, tile)) { Picture = PictureOf(thing.Slot), Grey = thing.Lacks, TakesFocus = false });
            if (i + 1 < things.Count) story.Add(new($"piece {i + 1} sign", PadElementKind.Label, new(x + one, story.Y, between, tile), i + 2 < things.Count ? "+" : "=", 30) { Centred = true, Strong = true, Ink = PadPicture.Dim, Inset = 0 });
            story.Add(new($"piece {i + 1} name", PadElementKind.Label, new(x - (between - 8) / 2, story.Y + tile + 2, wide, deep * line + 8), thing.Name, small) { Centred = true, Strong = true, Inset = 0 });
            story.Add(new($"piece {i + 1} says", PadElementKind.Label, new(x - (between - 8) / 2, story.Y + tile + 2 + deep * line + 8, wide, line), thing.Says, small) { Centred = true, Inset = 0, Ink = thing.Lacks ? PadPicture.Red : PadPicture.Dim });
        }
        if (joined < 1)
            for (var i = 0; i < parts.Length; i++)
                story.Add(new($"piece {i + 1} goes", PadElementKind.Art, new(story.X + (i + (things.Count - 1 - i) * joined) * (one + between) + 12, story.Y + 8, one - 24, tile - 16)) { Picture = PictureOf(parts[i]) });
        story.Y += tile + 2 + (deep + 1) * line + 16;
        story.Notes(verdict);
    }

    private PadSheetNote Verdict(AreaSchematicsBook book, PadCharacterSheet? points, AreaSchematicsView sheet)
    {
        if (!Learned(book, sheet))
        {
            var line = points?.Line(LineOf(sheet.Discipline));
            if (!IsNext(book, sheet)) return new($"First comes {book.Taught.FirstOrDefault(one => one.Discipline == sheet.Discipline && one.Page == book.Degrees[sheet.Discipline])?.Name}", Ink: PadPicture.Red, Strong: true);
            return line?.More is { Changed: true } ? new("It can be learned for 1 point", Ink: PadPicture.Green, Strong: true) : new(line?.Facts.LastOrDefault(note => note.Ink == PadPicture.Red)?.Text ?? "Not learned", Ink: PadPicture.Red, Strong: true);
        }
        if (Fresh(book, points, sheet)) return new("Learned with a point that is not kept yet", Ink: PadPicture.Taken, Strong: true);
        if (!game.Builds) return new("It is known", Strong: true);
        return sheet.Button == AssemblyButton.CanAssemble ? new("Can be built", Ink: PadPicture.Green, Strong: true) : new(sheet.ButtonText is { Length: > 0 } why ? why : sheet.Button == AssemblyButton.ItemMissing ? "A part is missing" : "The skill is too low", Ink: PadPicture.Red, Strong: true);
    }

    // ---- the buttons

    public string First => game.Builds ? Ready : Craft + "0";

    public static bool Chooses(string? id) => id is Ready or Found || Number(id, Craft) is not null;

    /// <summary>A point teaches the sheet in focus now.</summary>
    public bool Learns(PadCharacterSheet points, string? id) => game.Book is { } book && Find(book, id) is { } sheet && IsNext(book, sheet) && points.Line(LineOf(sheet.Discipline)).More is { Changed: true };

    /// <summary>X takes the point of the focus back: that of the last degree of its craft.</summary>
    public bool Returns(PadCharacterSheet points, string? id) => Line(points, id)?.Less is { Changed: true } && (Find(game.Book, id) is not { } sheet || sheet.Page == game.Book!.Degrees[sheet.Discipline] - 1);

    public string? NameOf(string? id) => Find(game.Book, id)?.Name;

    /// <summary>The name of the sheet when building it needs a degree whose point is not kept.</summary>
    public string? NotKept(PadCharacterSheet points, string? id) => game.Book is { } book && Find(book, id) is { } sheet
        && (Fresh(book, points, sheet) || Skills(sheet).Any(skill => points.Line(LineOf(skill.Craft)) is { Bought: > 0 } line && TechDegreeRules.ExpertisePercent(Math.Max(0, book.Degrees[skill.Craft] - line.Bought)) < skill.Needs)) ? sheet.Name : null;

    /// <summary>A sheet that is known and cannot be built takes A too: the button of the game then says why.</summary>
    public bool Builds(string? id) => game.Builds && game.Book is { } book && Find(book, id) is { } sheet && Learned(book, sheet);
    public bool CanBuild(string? id) => Find(game.Book, id) is { Button: AssemblyButton.CanAssemble };

    /// <returns>What the game says to that.</returns>
    public string Build(string? id)
    {
        if (Find(game.Book, id) is not { } sheet) return string.Empty;
        var can = sheet.Button == AssemblyButton.CanAssemble;
        var said = game.Build(sheet) ?? string.Empty;
        if (can) _built = (id, 0);
        return said;
    }

    public void Watch(double seconds) => _built.Ago += seconds;

    public string? Next(IReadOnlyList<PadElement> elements, PadDirection to, bool again) => PadChoiceColumn.Next(elements, held(), to, again, Column, List, null, (_at, _list?.Chosen));

    /// <summary>To the sheets of the row that is open.</summary>
    public void Enter(IReadOnlyList<PadElement> elements) { if (PadChoiceColumn.Next(elements, _at, PadDirection.Right, false, Column, List, null, (_at, _list?.Chosen)) is { } to) focus(to); }
}
