using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>A spell the hero keeps up.</summary>
/// <param name="Run">What stands for this one casting; the same spell can be kept up twice.</param>
/// <param name="Ending">Its end was asked already.</param>
/// <param name="Picture">The name of its icon for the canvas.</param>
public sealed record PadKeptSpell(int Run, int Spell, string Name, bool Ending, string Picture);

/// <summary>The thing in the hero's hand that has spells of its own.</summary>
/// <param name="Charges">Its charges in words, as the game tells them.</param>
public sealed record PadHeldSpells(string Name, string Charges, IReadOnlyList<PadHeldSpell> Spells);

/// <summary>One spell of the held thing.</summary>
/// <param name="Slot">Its place in the thing.</param>
/// <param name="Activates">A press casts it; one that acts by itself does not.</param>
public sealed record PadHeldSpell(int Slot, int Spell, string Name, bool Activates, string Picture);

/// <summary>What the page of spells asks of the game and orders it.</summary>
public interface IPadSpellsPort
{
    /// <summary>The hero's book, open on the college the pane of spells remembers; null without a hero.</summary>
    AreaSpellsPageView? Book { get; }
    /// <summary>Chooses a college, as a press on its button in the pane does.</summary>
    void Choose(int college);
    /// <summary>The spells that are kept up, in the order of their places.</summary>
    IReadOnlyList<PadKeptSpell> Kept { get; }
    /// <summary>How many places are open for them.</summary>
    int Places { get; }
    PadHeldSpells? Held { get; }
    /// <summary>What a spell tells of itself, by its number; null when the game has no text for it.</summary>
    string? Description(int spell);
    string Picture(int spell);
    /// <summary>What a spell does and takes when it is cast now, of the hero's own or of the held thing; null under rules that tell nothing.</summary>
    SpellAmountForecast? Amounts(int spell, bool held);
    /// <summary>The fatigue the hero's own cast takes now; null where the book's own cost stands.</summary>
    int? Cost(int spell);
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
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The page of spells: the colleges, the five spells of the chosen one beside them, below those the kept-up spells and the spells of the held thing, and the
/// explanation of what has the focus. The focus on a college chooses it, in the pane of the original too. Learning is on the page Character.
/// </summary>
/// <param name="held">The element that has the focus of the page now.</param>
/// <param name="focus">Puts the focus of the page on an element.</param>
/// <param name="put">Lays a spell on one of the ten buttons; null where that is not asked.</param>
public sealed class PadSpellsPage(IPadSpellsPort spells, PadPageFrame frame, Func<string?> held, Action<string> focus, PadPutPage? put = null) : IPadPage
{
    /// <summary>The actions of A, each for one kind of row.</summary>
    public const string Cast = "cast", End = "end", Enter = "enter", ToButton = "to a button";

    private const double Left = 96, Right = 1824, Top = 134, CollegeWidth = 380, Gap = 32, MiddleWidth = 710, Head = 44, Side = 32, TitleSize = 34, FactSize = 24, FactPitch = 40;
    private const double MiddleLeft = Left + CollegeWidth + Gap, PanelLeft = MiddleLeft + MiddleWidth + Gap, Pitch = PadList.RowHeight + PadList.Gap;
    // The rows for the kept-up spells and those of the held thing together; with more of them each list scrolls.
    private const int LowerRows = 5;
    private const double LowerTop = Top + 5 * Pitch + 8;
    private const string College = "college ", Spell = "spell ", Kept = "kept ", Held = "held ";
    private static readonly double[] TextSizes = [28, 26, 24];
    private static readonly PadBox Panel = new(PanelLeft, Top, Right - PanelLeft, PadPageFrame.Bottom - Top);

    // The remembered college stays in sight while the focus is beside the list.
    private readonly PadList _colleges = new("colleges", new(Left, Top, CollegeWidth, PadPageFrame.Bottom - Top), "No college",
        () => held() is { } now && Number(now, College) is not null ? now : spells.Book is { } book ? College + book.College : null);
    private readonly PadList _book = new("spells", new(MiddleLeft, Top, MiddleWidth, 5 * Pitch), "No spell", held);
    private (int Kept, int Held) _shares = (-1, -1);
    private PadList _kept = null!, _held = null!;
    // The focus the page saw last: only a focus that came to a college chooses it, so what the mouse chose meanwhile stays.
    private string? _seen;

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Spells, parts: false,
        PadLayer.Row(Cast, "Cast", ControllerButtons.A), PadLayer.Row(End, "End it", ControllerButtons.A), PadLayer.Row(Enter, "To its spells", ControllerButtons.A), PadLayer.Row(ToButton, "To a button", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    /// <summary>The page opens for the first time on the first spell of the college the game remembers, or on the college itself when the hero knows none of it.</summary>
    public void OnTop()
    {
        if (held() is null && spells.Book is { } book) focus(book.Rank > 0 ? Spell + book.Spells[0].Spell : College + book.College);
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (spells.Book is not { } book) return [];
        var now = held();
        if (Number(now, College) is { } wanted && wanted != book.College)
        {
            if (now != _seen && !spells.Locked)
            {
                spells.Choose(wanted);
                book = spells.Book ?? book;
            }
            else focus(College + book.College);
        }
        _seen = now;
        var (kept, thing, college) = (spells.Kept, spells.Held, College + book.College);
        Share(kept.Count, thing?.Spells.Count);
        // The two lists below the book scroll, so their neighbours are named: a row out of sight may lie over the other list. The first and the last row of the three lists name themselves: beyond them lies only a college, and the
        // focus would choose it.
        var lastKept = kept.Count > 0 ? Kept + kept[^1].Run : _kept.Nothing;
        // The thing left the hand: the focus goes to the list above, not to the first college, which would choose it.
        if (thing is null && now is not null && now.StartsWith(Held, StringComparison.Ordinal)) focus(lastKept);
        var firstHeld = thing is null ? null : thing.Spells.Count > 0 ? Held + thing.Spells[0].Slot : _held.Nothing;
        var last = thing is null ? lastKept : thing.Spells.Count > 0 ? Held + thing.Spells[^1].Slot : _held.Nothing;
        var first = Spell + book.Spells[0].Spell;
        var elements = new List<PadElement>(frame.Elements(PadTab.Spells, [], 0));
        elements.AddRange(_colleges.Elements([.. book.Colleges.Select(tab => new PadListRow(College + tab.College, tab.Name) { Detail = tab.Mastered ? "mastered" : tab.Rank > 0 ? $"{tab.Rank} of {AreaSpellsPage.Ranks}" : string.Empty, Grey = tab.Rank == 0 })])
            .Select(element => element.Kind == PadElementKind.Entry ? element with { Right = first, Marked = element.Id == college && element.Id != now } : element));
        elements.AddRange(_book.Elements([.. book.Spells.Select(row => new PadListRow(Spell + row.Spell, row.Name)
        {
            Picture = spells.Picture(row.Spell), Grey = row.State != AreaSpellState.Known,
            Detail = row.State != AreaSpellState.Known ? "not learned" : string.Join(" · ", new[] { kept.Any(run => run.Spell == row.Spell) ? "kept up" : null, (spells.Cost(row.Spell) ?? row.Cost) is { } cost ? $"{cost} fatigue" : null }.OfType<string>()),
        })]).Select(element => element with { Left = college, Marked = false, Up = element.Id == first ? first : null }));
        elements.Add(Heading("kept head", LowerTop, $"Kept up now: {kept.Count} of {spells.Places}", string.Empty));
        elements.AddRange(_kept.Elements([.. kept.Select(run => new PadListRow(Kept + run.Run, run.Name) { Picture = run.Picture, Grey = run.Ending, Detail = run.Ending ? "ending" : string.Empty })])
            .Select(element => element with { Left = college, Marked = false, Down = element.Id == lastKept ? firstHeld ?? last : null }));
        if (thing is not null)
        {
            elements.Add(Heading("held head", LowerTop + Head + _shares.Kept * Pitch, thing.Name, thing.Charges));
            elements.AddRange(_held.Elements([.. thing.Spells.Select(row => new PadListRow(Held + row.Slot, row.Name) { Picture = row.Picture, Grey = !row.Activates, Detail = row.Activates ? string.Empty : "acts by itself" })])
                .Select(element => element with { Left = college, Marked = false, Up = element.Id == firstHeld ? lastKept : null, Down = element.Id == last ? last : null }));
        }
        elements.Add(new("panel", PadElementKind.Panel, Panel));
        elements.AddRange(Explained(book, kept, thing, now));
        return elements;
    }

    private static PadElement Heading(string id, double top, string text, string detail) => new(id, PadElementKind.Label, new(MiddleLeft, top, MiddleWidth, Head), text, FactSize) { Detail = detail };

    // As many rows as there are spells; the two lists share the place below the book, and none goes below two rows.
    private void Share(int kept, int? thing)
    {
        var second = thing is { } count ? Math.Clamp(count, 1, Math.Max(2, LowerRows - Math.Max(1, kept))) : 0;
        var shares = (thing is null ? LowerRows : Math.Clamp(kept, 1, LowerRows - second), second);
        if (_shares == shares) return;
        _shares = shares;
        _kept = new("kept", new(MiddleLeft, LowerTop + Head, MiddleWidth, _shares.Kept * Pitch), "None", held);
        _held = new("held", new(MiddleLeft, LowerTop + 2 * Head + _shares.Kept * Pitch, MiddleWidth, Math.Max(1, _shares.Held) * Pitch), "No spell to cast", held);
    }

    // The name, where it is from, the facts, then the text of the game, as large as the panel allows.
    private IEnumerable<PadElement> Explained(AreaSpellsPageView book, IReadOnlyList<PadKeptSpell> kept, PadHeldSpells? thing, string? now)
    {
        var (title, from, text) = (string.Empty, string.Empty, (string?)null);
        var facts = new List<(string Name, string Value)>();
        if (Number(now, Spell) is { } number && book.Spells.FirstOrDefault(row => row.Spell == number) is { } spell)
        {
            var known = spell.State == AreaSpellState.Known;
            (title, from, text) = (spell.Name, $"{book.Colleges[book.College].Name}, spell {spell.Rank} of {AreaSpellsPage.Ranks}", spell.Description);
            if (!known) facts.Add(("Not learned", "learn it on the page Character"));
            if (spells.Amounts(number, held: false) is { } told) { facts.AddRange(SpellAmountText.Lines(told, spells.Creature)); facts.AddRange(SpellAmountText.PriceLines(told)); }
            else
            {
                if (spell.Cost is { } cost) facts.Add(("Cost", $"{cost} fatigue"));
                if (spell.MaintainCost is { } keep) facts.Add(SpellAmountText.Upkeep($"{keep}", spell.MaintainPeriod));
            }
            if (known) facts.Add(("In a turn", $"{spells.CastPoints} points"));
            else { facts.Add(("Level", $"{spell.MinimumLevel}")); facts.Add(("Willpower", $"{spell.MinimumWillpower}")); }
        }
        else if (Number(now, Kept) is { } run && kept.FirstOrDefault(entry => entry.Run == run) is { } one)
            (title, from, text) = (one.Name, one.Ending ? "It is ending" : "You keep it up now", spells.Description(one.Spell));
        else if (Number(now, Held) is { } slot && thing?.Spells.FirstOrDefault(row => row.Slot == slot) is { } own)
        {
            (title, from, text) = (own.Name, thing.Name, spells.Description(own.Spell));
            facts.Add(("Left", thing.Charges));
            if (own.Activates)
            {
                if (spells.Amounts(own.Spell, held: true) is { } told) { facts.AddRange(SpellAmountText.Lines(told, spells.Creature)); facts.AddRange(SpellAmountText.PriceLines(told)); }
                facts.Add(("In a turn", $"{spells.CastPoints} points"));
            }
        }
        else if (Number(now, College) is not null)
        {
            var tab = book.Colleges[book.College];
            (title, from, text) = (tab.Name, tab.Rank == 0 ? "No spell of it is learned" : $"{tab.Rank} of {AreaSpellsPage.Ranks} spells learned", tab.Description);
        }
        if (title.Length == 0) yield break;
        var (x, width) = (Panel.X + Side, Panel.Width - 2 * Side);
        yield return new("open title", PadElementKind.Title, new(x, Panel.Y + 20, width, 48), title, TitleSize);
        yield return new("open from", PadElementKind.Label, new(x, Panel.Y + 72, width, FactPitch), from, FactSize);
        var top = Panel.Y + 124;
        foreach (var (name, value) in facts)
        {
            yield return new("fact " + name, PadElementKind.Label, new(x, top, width, FactPitch), name, FactSize) { Detail = value };
            top += FactPitch;
        }
        if (text is not { Length: > 0 }) yield break;
        top += 20;
        var height = Panel.Bottom - 24 - top;
        var size = TextSizes.FirstOrDefault(size => PadPicture.TextHeight(text, width, size, false, spells.Measure) <= height, TextSizes[^1]);
        yield return new("open text", PadElementKind.Reading, new(x, top, width, height), text, size);
    }

    public bool Can(string action, string? focus) => action switch
    {
        Cast => !spells.Locked && (Number(focus, Spell) is { } spell ? spells.Book?.Spells.Any(row => row.Spell == spell && row.State == AreaSpellState.Known) == true
            : Number(focus, Held) is { } slot && spells.Held?.Spells.Any(row => row.Slot == slot && row.Activates) == true),
        End => !spells.Locked && Number(focus, Kept) is { } run && spells.Kept.Any(entry => entry.Run == run && !entry.Ending),
        Enter => Number(focus, College) is not null,
        ToButton => put is not null && !spells.Locked && EntryOf(focus) is not null,
        _ => true,
    };

    public void Do(string action, string? focused)
    {
        if (frame.Do(action)) return;
        switch (action)
        {
            case Enter when spells.Book is { } book: focus(Spell + book.Spells[0].Spell); break;
            case ToButton when EntryOf(focused) is { } entry: put!.Open(entry); break;
            case End when Number(focused, Kept) is { } run: spells.End(run); break;
            // The page goes first: what the game opens then, the choice of a target or the bag, stands alone.
            case Cast when Number(focused, Spell) is { } spell: frame.Leave(); Told(spells.Cast(spell)); break;
            case Cast when Number(focused, Held) is { } slot: frame.Leave(); Told(spells.CastHeld(slot)); break;
        }
    }

    // As the pane of the original, which lists the known spells, and that of the held thing, which lets all of them be dragged.
    private HotkeyEntry? EntryOf(string? focus) => Number(focus, Spell) is { } spell ? spells.Book?.Spells.Any(row => row.Spell == spell && row.State == AreaSpellState.Known) == true ? HotkeyEntry.ForSpell(spell) : null
        : Number(focus, Held) is { } slot ? spells.HeldEntry(slot) : null;

    private void Told(string? refusal) { if (refusal is { Length: > 0 }) frame.Tell(refusal); }

    public bool GoBack() { frame.Leave(); return true; }

    private static int? Number(string? id, string kind) => id is not null && id.StartsWith(kind, StringComparison.Ordinal) && int.TryParse(id.AsSpan(kind.Length), out var number) ? number : null;
}
