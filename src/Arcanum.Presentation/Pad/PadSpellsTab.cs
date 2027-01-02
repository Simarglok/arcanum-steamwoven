using System.Globalization;
using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>A spell the hero keeps up.</summary>
/// <param name="Run">What stands for this one casting; the same spell can be kept up twice.</param>
/// <param name="Ending">Its end was asked already.</param>
/// <param name="Picture">The name of its icon for the canvas.</param>
public sealed record PadKeptSpell(int Run, int Spell, string Name, bool Ending, string Picture);

/// <summary>The thing in the hero's hand that has spells of its own.</summary>
/// <param name="Charges">Its charges in words, as the game tells them.</param>
/// <param name="Picture">The name of its own picture.</param>
public sealed record PadHeldSpells(string Name, string Charges, IReadOnlyList<PadHeldSpell> Spells, string? Picture = null);

/// <summary>One spell of the held thing.</summary>
/// <param name="Slot">Its place in the thing.</param>
/// <param name="Activates">A press casts it; one that acts by itself does not.</param>
public sealed record PadHeldSpell(int Slot, int Spell, string Name, bool Activates, string Picture);

/// <summary>What the tab of the spells asks of the game beside the sheet, and orders it: all that is only the hero's.</summary>
public interface IPadSpellsPort
{
    /// <summary>The college the pane of spells remembers.</summary>
    int College { get; }
    /// <summary>Chooses a college, as a press on its button in the pane does.</summary>
    void Choose(int college);
    /// <summary>The spells that are kept up, in the order of their places.</summary>
    IReadOnlyList<PadKeptSpell> Kept { get; }
    /// <summary>How many places are open for them.</summary>
    int Places { get; }
    PadHeldSpells? Held { get; }
    /// <summary>What a spell tells of itself, by its number; null when the game has no text for it.</summary>
    string? Description(int spell);
    /// <summary>What a spell does and takes when it is cast now, of the hero's own or of the held thing; null under rules that tell nothing.</summary>
    SpellAmountForecast? Amounts(int spell, bool held);
    /// <summary>The name of a creature a spell brings, by the number of its prototype file; null without one.</summary>
    string? Creature(int prototype);
    /// <summary>What a cast costs in a round.</summary>
    int CastPoints { get; }
    /// <summary>The turn of another: nothing is cast, ended or chosen.</summary>
    bool Locked { get; }
    /// <summary>Casts as a press in the pane does: the game opens the choice of a target, or the bag for a spell on a thing, or casts at once.</summary>
    /// <returns>Why nothing came of it, in words; null when something did, or the game told it itself.</returns>
    string? Cast(int spell);
    /// <summary>The same for a spell of the held thing.</summary>
    string? CastHeld(int slot);
    void End(int run);
    /// <summary>What a slot of the bar holds for a spell of the held thing; null when it is gone.</summary>
    HotkeyEntry? HeldEntry(int slot);
}

/// <summary>
/// The tab Spells of the page Character: at the left all known spells, the thing in hand and the sixteen colleges, beside them the spells of the chosen row, those not learned too, at the right what has the focus, and below the
/// spells that are active. What is learned is a point of the sheet; who may cast and what it costs is the game's.
/// </summary>
/// <param name="spells">Null for a new character, who only learns.</param>
/// <param name="held">The element that has the focus of the page now.</param>
/// <param name="focus">Puts the focus of the page on an element.</param>
/// <param name="filled">How far the button is held that ends a spell, 0 to 1.</param>
/// <param name="put">The ten buttons; null where nothing is put on them.</param>
internal sealed class PadSpellsTab(IPadCharacterPort game, IPadSpellsPort? spells, Func<string?> held, Action<string> focus, Func<double> filled, PadPutPage? put)
{
    public const string Known = "spells known", Thing = "spells held";
    private const string College = "college ", Spell = "spell ", Own = "held ", Kept = "kept ", Column = "colleges", List = "spells", Active = "active";
    // The active spells at the foot: their heading, and the five places side by side.
    private const double Tile = 80, Gap = 8, FootLeft = 96, FootWidth = PadChoiceColumn.ListLeft + PadChoiceColumn.ListWidth - FootLeft, Text = 24, Small = 22;
    private static readonly double One = (FootWidth - Gap * (MaintainBarRules.Slots - 1)) / MaintainBarRules.Slots;

    // The heading is higher for a larger text.
    private double Head => game.Look.Text == 1 ? 40 : 52;
    private double Low => PadPageFrame.Bottom - Tile - Head;

    private PadList? _column, _list;
    private double _bottom;
    private string? _at, _seen;
    private int _college = -1;

    // Another person's spells are only told, and a new character has nothing to cast with yet.
    private IPadSpellsPort? Mine => game.Hero is not null ? spells : null;

    private static int? Number(string? id, string kind) => id is not null && id.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(id.AsSpan(kind.Length), CultureInfo.InvariantCulture, out var number) ? number : null;

    /// <summary>The spell a row of the list stands for, with the page of its college.</summary>
    private static (AreaSpellsPageView Page, AreaSpellRow Row)? Find(PadCharacterSheet sheet, string? id) =>
        Number(id, Spell) is { } number && sheet.Colleges.ElementAtOrDefault(number / AreaSpellsPage.Ranks) is { } page && page.Spells.FirstOrDefault(row => row.Spell == number) is { } row ? (page, row) : null;

    private PadHeldSpell? OfThing(string? id) => Number(id, Own) is { } slot ? Mine?.Held?.Spells.FirstOrDefault(own => own.Slot == slot) : null;
    private PadKeptSpell? Running(string? id) => Mine is not { } mine ? null : Number(id, Kept) is { } run ? mine.Kept.FirstOrDefault(kept => kept.Run == run) : Number(id, Spell) is { } spell ? mine.Kept.FirstOrDefault(kept => kept.Spell == spell && !kept.Ending) : null;

    private static string LineOf(AreaSpellsPageView page) => College + page.College.ToString(CultureInfo.InvariantCulture);

    /// <summary>The line of the sheet the focus is about: that of a college, also from one of its spells.</summary>
    public PadSheetLine? Line(PadCharacterSheet sheet, string? id) => Find(sheet, id) is var (page, _) ? sheet.Line(LineOf(page)) : Number(id, College) is not null ? sheet.Line(id!) : null;

    /// <summary>The page turns to the tab, with the focus it had: another college that the pane has now takes its place.</summary>
    public void Show()
    {
        if (Mine is not { } mine || _college < 0 || mine.College == _college || _at is null || Number(_at, College) is null) return;
        _college = mine.College;
        _at = College + _college.ToString(CultureInfo.InvariantCulture);
        focus(_at);
    }

    // Which row of the column is open. The focus that comes to one opens it, and a college becomes the one of the pane; what the mouse chose meanwhile in the pane stays.
    private string Open(PadCharacterSheet sheet)
    {
        var (now, mine) = (held(), Mine);
        var came = now != _seen;
        _seen = now;
        // Over another person's sheet nothing is chosen in the hero's pane; what it has counts again over his.
        if (mine is null) _college = -1;
        if (mine is not null && mine.College != _college)
        {
            _college = mine.College;
            if (_at is null || Number(_at, College) is not null)
            {
                _at = College + _college.ToString(CultureInfo.InvariantCulture);
                if (Number(now, College) is not null) focus(_at);
                return _at;
            }
        }
        if (came && (now is Known or Thing || Number(now, College) is not null))
        {
            _at = now;
            if (Number(now, College) is { } college && mine is { Locked: false }) { if (college != mine.College) mine.Choose(college); _college = mine.College; }
        }
        _at ??= College + sheet.Colleges.FirstOrDefault(page => page.Rank > 0) switch { { } page => page.College.ToString(CultureInfo.InvariantCulture), null => "0" };
        // The thing left the hand.
        if (_at == Thing && mine?.Held is null) { _at = Known; if (now == Thing || Number(now, Own) is not null) focus(Known); }
        return _at!;
    }

    public IEnumerable<PadElement> Elements(PadCharacterSheet sheet, PadBox panel)
    {
        if (sheet.Colleges.Count == 0) return [new("panel", PadElementKind.Panel, panel)];
        var (at, now, mine) = (Open(sheet), held(), Mine);
        var bottom = mine is null ? PadPageFrame.Bottom : Low - 12;
        if (_bottom != bottom) (_bottom, _column, _list) = (bottom, PadChoiceColumn.Column(Column, true, bottom, () => held() is { } row && (row is Known or Thing || Number(row, College) is not null) ? row : _at), PadChoiceColumn.Rows(List, bottom, "You know no spell yet", held));
        var elements = new List<PadElement>(PadChoiceColumn.Settled(_column!.Elements(PadChoiceColumn.Roomy(Choices(sheet, mine), PadChoiceColumn.LeftWidth, PadChoiceColumn.RowHeight, game.Look.Text, game.Measure)), at, now));
        var shown = at == Thing ? mine!.Held!.Spells.Select(OwnRow) : at == Known ? sheet.Colleges.SelectMany(page => page.Spells.Where(row => row.State == AreaSpellState.Known).Select(row => Row(sheet, page, row))) : sheet.Colleges[Number(at, College)!.Value] is var open ? open.Spells.Select(row => Row(sheet, open, row)) : [];
        var rows = PadChoiceColumn.Settled(_list!.Elements(PadChoiceColumn.Roomy(shown, PadChoiceColumn.ListWidth, PadList.RowHeight, game.Look.Text, game.Measure)), null, now).ToArray();
        foreach (var row in rows)
        {
            elements.Add(row);
            if (!row.Hidden && EntryOf(sheet, row.Id) is { } entry && put?.PlaceOf(entry) is { } place) elements.AddRange(PadChoiceColumn.Signs(row, place, 62, row.Box.CentreY - 20, game.Measure));
        }
        if (mine is not null) elements.AddRange(Actives(sheet, mine, now));
        elements.AddRange(Tells(sheet, mine, now is null || now == _list.Nothing ? at : now, panel));
        return elements;
    }

    private static IEnumerable<PadListRow> Choices(PadCharacterSheet sheet, IPadSpellsPort? mine)
    {
        yield return new(Known, "All known") { Detail = $"{sheet.Colleges.Sum(page => page.Rank)}" };
        if (mine?.Held is { } thing) yield return new(Thing, thing.Name) { Detail = $"{thing.Spells.Count}", Picture = thing.Picture, Square = thing.Picture is not null, Round = true };
        foreach (var page in sheet.Colleges)
            yield return new(LineOf(page), page.Colleges[page.College].Name)
            {
                Detail = $"{page.Rank} of {AreaSpellsPage.Ranks}", Picture = PadArt.College(page.College), Square = true, Round = true, Grey = page.Rank == 0, ValueInk = page.Rank > page.FloorRank ? PadPicture.Taken : null,
            };
    }

    private static PadListRow OwnRow(PadHeldSpell own) => new(Own + own.Slot, own.Name) { Picture = own.Picture, Square = true, Detail = own.Activates ? string.Empty : "acts by itself" };

    private PadListRow Row(PadCharacterSheet sheet, AreaSpellsPageView page, AreaSpellRow row)
    {
        var (says, ink) = State(sheet, page, row);
        return new(Spell + row.Spell, row.Name) { Picture = PadArt.Spell(row.Spell), Square = true, Grey = row.State != AreaSpellState.Known, Detail = says, ValueInk = ink };
    }

    private static bool Fresh(AreaSpellsPageView page, AreaSpellRow row) => row.State == AreaSpellState.Known && row.Rank > page.FloorRank;

    // What a row says at its end.
    private (string Says, PadColour? Ink) State(PadCharacterSheet sheet, AreaSpellsPageView page, AreaSpellRow row) =>
        Fresh(page, row) ? ("learned, not kept", PadPicture.Taken)
        : row.State == AreaSpellState.Known ? (string.Join(" · ", new[] { Mine?.Kept.Any(run => run.Spell == row.Spell) == true ? "active" : null, row.Cost is { } cost ? $"{cost} fatigue" : null }.OfType<string>()), null)
        : row.State == AreaSpellState.Next && sheet.Line(LineOf(page)).More is { } more ? Lacks(sheet, row, more) is { } why ? (why, PadPicture.Red) : ("Learn · 1 point", PadPicture.Green)
        : (Asks(sheet, row), null);

    private static string Asks(PadCharacterSheet sheet, AreaSpellRow row) => $"level {row.MinimumLevel}, {sheet.Called(CharacterStat.Willpower)} {row.MinimumWillpower}";

    // What keeps the next spell away, in few words; null when a point buys it.
    private static string? Lacks(PadCharacterSheet sheet, AreaSpellRow row, PointChange more) => more.Changed ? null : sheet.View.Level < row.MinimumLevel ? $"needs level {row.MinimumLevel}"
        : sheet.Now(CharacterStat.Willpower) < row.MinimumWillpower ? $"needs {sheet.Called(CharacterStat.Willpower)} {row.MinimumWillpower}" : more.Status == PointChangeStatus.NotEnoughPoints ? "no points left" : "cannot be learned now";

    // ---- the active spells

    private IEnumerable<PadElement> Actives(PadCharacterSheet sheet, IPadSpellsPort mine, string? now)
    {
        var (kept, places) = (mine.Kept, mine.Places);
        PadElement Words(string id, string text, bool strong) => new(id, PadElementKind.Label, new(FootLeft + 4, Low, FootWidth - 8, Head - 10), strong ? text : string.Empty, Text) { Settled = true, Strong = strong, Detail = strong ? string.Empty : text };
        yield return Words("active head", $"Active spells: {kept.Count} of {places}", true);
        var upkeep = kept.Select(run => sheet.Colleges[run.Spell / AreaSpellsPage.Ranks].Spells[run.Spell % AreaSpellsPage.Ranks]).ToArray();
        var aMinute = upkeep.Sum(row => row is { MaintainCost: { } cost, MaintainPeriod: > 0 and var period } ? cost * 60d / period : 0);
        if (aMinute > 0) yield return Words("active sum", $"{Math.Round(aMinute)} fatigue a minute", false);
        for (var i = 0; i < Math.Max(MaintainBarRules.Slots, kept.Count); i++)
        {
            var box = new PadBox(FootLeft + i * (One + Gap), Low + Head, One, Tile);
            if (i >= kept.Count)
            {
                yield return new($"place {i + 1}", PadElementKind.Entry, box, i < places ? "free" : string.Empty, Text) { Settled = true, TakesFocus = false, Grey = true, Centred = true, Head = i < places ? PadHead.None : PadHead.Locked };
                continue;
            }
            var (run, id) = (kept[i], Kept + kept[i].Run);
            yield return new(id, PadElementKind.Entry, box, List: Active) { Settled = true, Square = true, Picture = run.Picture, Grey = run.Ending, Part = now == id ? filled() : 0 };
            var (gap, size) = PadPicture.Seat(Tile);
            var words = new PadBox(box.X + gap + size + 10, box.Y + 6, One - gap - size - 18, Tile - 12);
            var says = run.Ending ? "ending" : upkeep[i] is { MaintainCost: { } cost, MaintainPeriod: { } period } ? $"{cost} each {period} s" : string.Empty;
            // A name has to fit at the size of the text: else the picture alone stands there, and the panel tells it.
            var name = new PadElement(id + " name", PadElementKind.Label, words, run.Name, Small) { Settled = true, Strong = true, On = id, Inset = 0 };
            var usual = PadStory.Usual(game.Measure, game.Look.Text);
            bool Fits(PadElement label) => PadPicture.Fits(label with { TextSize = Small * game.Look.Text, Larger = game.Look.Text }, false, GlyphFamily.Xbox, usual);
            if (!Fits(name)) continue;
            // One too long for one line takes the place of the cost, which the panel tells too.
            var half = words with { Height = words.Height / 2 };
            var price = new PadElement(id + " cost", PadElementKind.Label, half with { Y = words.CentreY }, says, Small) { Settled = true, On = id, Inset = 0, Ink = PadPicture.Dim };
            var both = says.Length > 0 && Fits(name with { Box = half }) && Fits(price);
            yield return both ? name with { Box = half } : name;
            if (both) yield return price;
        }
    }

    // ---- the panel

    private static PadElement Sign(string picture, bool round) => new("sign", PadElementKind.Label, default) { Picture = picture, Square = true, Round = round };

    private IReadOnlyList<PadElement> Tells(PadCharacterSheet sheet, IPadSpellsPort? mine, string id, PadBox panel)
    {
        var story = new PadStory(panel, game.Measure, game.Look.Text);
        if (Number(id, College) is { } number) OfCollege(story, sheet, sheet.Colleges[number]);
        else if (Find(sheet, id) is var (page, row)) OfSpell(story, sheet, mine, page, row);
        else if (Running(id) is { } run)
        {
            story.Head(Sign(run.Picture, false), run.Name, run.Ending ? "It is ending" : "It is active now");
            story.Notes(Facts(mine!.Amounts(run.Spell, held: false), sheet.Colleges[run.Spell / AreaSpellsPage.Ranks].Spells[run.Spell % AreaSpellsPage.Ranks], price: false));
            story.Read(mine.Description(run.Spell) ?? string.Empty);
        }
        else if (OfThing(id) is { } own && mine?.Held is { } of)
        {
            story.Head(Sign(own.Picture, false), own.Name, of.Name);
            story.Notes([.. own.Activates ? Facts(mine.Amounts(own.Spell, held: true), null, price: true) : [], new("Left", of.Charges), .. own.Activates ? [Turn(mine)] : Array.Empty<PadSheetNote>()]);
            story.Read(mine.Description(own.Spell) ?? string.Empty);
        }
        else if (id == Thing && mine?.Held is { } thing)
        {
            story.Head(thing.Picture is { } picture ? Sign(picture, true) : null, thing.Name, "You hold it");
            story.Notes([new("Left", thing.Charges)]);
            story.Read("What the thing in your hand can do. It costs its charges and not your fatigue.");
        }
        else
        {
            var (all, colleges) = (sheet.Colleges.Sum(one => one.Rank), sheet.Colleges.Count(one => one.Rank > 0));
            story.Head(null, "All known", $"{all} spell{(all == 1 ? "" : "s")} of {colleges} college{(colleges == 1 ? "" : "s")}");
            story.Read(mine is null ? "Every spell that is learned." : "Every spell you have learned, to cast it or to put it on a button. What you can still learn stands in its college.");
        }
        return story.Elements;
    }

    private PadSheetNote Turn(IPadSpellsPort mine) => new("In a turn", $"{mine.CastPoints} points");

    private IReadOnlyList<PadSheetNote> Facts(SpellAmountForecast? told, AreaSpellRow? row, bool price)
    {
        PadSheetNote Note((string Name, string Value) line) => new(line.Name, line.Value);
        if (told is not null) return [.. SpellAmountText.Lines(told, Mine!.Creature).Select(Note), .. SpellAmountText.PriceLines(told).Skip(price || told.Price.Cast <= 0 ? 0 : 1).Select(Note)];
        return [.. price && row?.Cost is { } cost ? [new("Cost", $"{cost} fatigue")] : Array.Empty<PadSheetNote>(), .. row?.MaintainCost is { } keep ? [Note(SpellAmountText.Upkeep($"{keep}", row.MaintainPeriod))] : Array.Empty<PadSheetNote>()];
    }

    private void OfCollege(PadStory story, PadCharacterSheet sheet, AreaSpellsPageView page)
    {
        var (tab, line) = (page.Colleges[page.College], sheet.Line(LineOf(page)));
        story.Head(Sign(PadArt.College(page.College), true), tab.Name, $"College of magick, {(tab.Mastered ? "mastered" : $"{page.Rank} of {AreaSpellsPage.Ranks} spells")}");
        story.Steps(AreaSpellsPage.Ranks, page.Rank - line.Bought, line.Bought);
        story.Read(tab.Description ?? string.Empty);
        story.Names(page.Spells.Select(row => (row.Name, Fresh(page, row) ? "not kept" : row.State == AreaSpellState.Known ? "known" : $"level {row.MinimumLevel}", row.State == AreaSpellState.Known, Fresh(page, row) ? PadPicture.Taken : (PadColour?)null)));
        story.Notes([.. line.Facts, .. Ready(line, page.NextSpell?.Name)]);
    }

    private static PadSheetNote[] Ready(PadSheetLine line, string? next) => line.More is { Changed: true } && next is not null ? [new($"{next} can be learned now", Ink: PadPicture.Green, Strong: true)] : [];

    private void OfSpell(PadStory story, PadCharacterSheet sheet, IPadSpellsPort? mine, AreaSpellsPageView page, AreaSpellRow row)
    {
        var (known, line) = (row.State == AreaSpellState.Known, sheet.Line(LineOf(page)));
        story.Head(Sign(PadArt.Spell(row.Spell), false), row.Name, $"{page.Colleges[page.College].Name}, spell {row.Rank} of {AreaSpellsPage.Ranks}");
        PadSheetNote Needs(string name, int least, int has) => new(name, game.Person is null ? $"{least}, you have {has}" : $"{least}", Ink: has < least ? PadPicture.Red : null);
        story.Notes([.. Facts(mine?.Amounts(row.Spell, held: false), row, price: true), .. known ? mine is null ? [] : [Turn(mine)] : new[] { Needs("Level", row.MinimumLevel, sheet.View.Level), Needs(sheet.Called(CharacterStat.Willpower), row.MinimumWillpower, sheet.Now(CharacterStat.Willpower)) }]);
        if (EntryOf(sheet, Spell + row.Spell) is { } entry && put?.PlaceOf(entry) is { } place)
        {
            var lies = new PadElement("lies", PadElementKind.Label, new(story.X, story.Y, story.Width, 44), "On the button", 22) { Ink = PadPicture.Dim, Inset = 0 };
            story.Add(lies);
            foreach (var sign in PadChoiceColumn.Signs(lies, place, 0, story.Y + 2, game.Measure)) story.Add(sign);
            story.Y += 48;
        }
        story.Read(row.Description ?? string.Empty);
        if (Fresh(page, row)) story.Notes([new("Learned with a point that is not kept yet", Ink: PadPicture.Taken, Strong: true)]);
        else if (row.State == AreaSpellState.Next) story.Notes([.. line.Facts.Where(note => note.Ink != PadPicture.Taken), .. Ready(line, row.Name)]);
        else if (!known && page.NextSpell is { } first && line.More is not null) story.Notes([new($"First comes {first.Name}", Ink: PadPicture.Red, Strong: true)]);
    }

    // ---- the buttons

    public bool Chooses(string? id) => id is Known or Thing || Number(id, College) is not null;

    /// <summary>A point learns the spell in focus now.</summary>
    public static bool Learns(PadCharacterSheet sheet, string? id) => Find(sheet, id) is var (page, row) && row.State == AreaSpellState.Next && sheet.Line(LineOf(page)).More is { Changed: true };

    /// <summary>X takes the point of the focus back: that of the last spell of its college.</summary>
    public bool Returns(PadCharacterSheet sheet, string? id) => Line(sheet, id)?.Less is { Changed: true } && (Find(sheet, id) is not var (page, row) || row.Rank == page.Rank);

    /// <summary>The name of a spell that was learned with a point that is not kept.</summary>
    public static string? NotKept(PadCharacterSheet sheet, string? id) => Find(sheet, id) is var (page, row) && Fresh(page, row) ? row.Name : null;

    public static string? NameOf(PadCharacterSheet sheet, string? id) => Find(sheet, id)?.Row.Name;

    public bool Casts(PadCharacterSheet sheet, string? id) => Mine is { Locked: false } && (Find(sheet, id) is var (_, row) && row.State == AreaSpellState.Known || OfThing(id) is { Activates: true });

    /// <returns>As <see cref="IPadSpellsPort.Cast"/>.</returns>
    public Func<string?>? Cast(string? id) => spells is null ? null : Number(id, Spell) is { } spell ? () => spells.Cast(spell) : Number(id, Own) is { } slot ? () => spells.CastHeld(slot) : null;

    public bool Ends(string? id) => Mine is { Locked: false } && Running(id) is { Ending: false };
    /// <summary>The focus is on the place of an active spell, where a short press does nothing.</summary>
    public static bool OnPlace(string? id) => Number(id, Kept) is not null;
    /// <returns>The name of the spell that ends.</returns>
    public string? End(string? id) { if (Running(id) is not { } run) return null; Mine!.End(run.Run); return run.Name; }

    /// <summary>What can lie on a button: a known spell, or any one of the held thing, as in the panes of the original.</summary>
    public HotkeyEntry? EntryOf(PadCharacterSheet sheet, string? id) => Mine is not { Locked: false } mine ? null : Find(sheet, id) is var (_, row) ? row.State == AreaSpellState.Known ? HotkeyEntry.ForSpell(row.Spell) : null : Number(id, Own) is { } slot ? mine.HeldEntry(slot) : null;

    public string? Next(IReadOnlyList<PadElement> elements, PadDirection to, bool again) => PadChoiceColumn.Next(elements, held(), to, again, Column, List, Active, (_at, _list?.Chosen));

    /// <summary>The first focus: the first known spell of the college that is open, else the college.</summary>
    public string First(PadCharacterSheet sheet) => Open(sheet) is var at && Number(at, College) is { } college && sheet.Colleges.ElementAtOrDefault(college) is { Rank: > 0 } page ? Spell + page.Spells[0].Spell : at;
}
