using System.Text;
using Arcanum.Data.Messages;
using Arcanum.Data.Written;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The builds of a writing. Each is that of its window in the original; only a book has a spine.</summary>
public enum PadWritingKind { Book, Note, Newspaper, OldNewspaper, Telegram, Picture, Plaque }

/// <summary>One paragraph of a writing. An empty text is a free line.</summary>
/// <param name="Picture">A drawing stands here in the original's picture.</param>
public sealed record PadReadingPart(string Text, bool Centred = false, PadLetter Letter = PadLetter.Interface, bool Picture = false)
{
    /// <summary>A heading stays with what follows it. A longer centred text is a verse or an inscription.</summary>
    public bool Heads => Centred && !Picture && Text.Length is > 0 and <= 60;
}

/// <summary>
/// A document as text: every word of it in its order and its letters, without the place it has in the original's picture. What only draws there goes: the letters of an art font whose signs are
/// drawings, the ornaments around a heading, rows of empty lines.
/// </summary>
/// <param name="Header">What is printed on the sheet, in the original's order: the form of a telegram, the head of a newspaper. Empty for the other kinds.</param>
/// <param name="Headline">The first news of a newspaper, over its first two columns.</param>
public sealed record PadReadingText(PadWritingKind Kind, IReadOnlyList<string> Header, IReadOnlyList<PadReadingPart> Headline, IReadOnlyList<PadReadingPart> Parts)
{
    /// <summary>The old news the original fills the free rest of a newspaper's columns with, each with its heading and each once, in its order.</summary>
    public IReadOnlyList<IReadOnlyList<PadReadingPart>> Fillers { get; init; } = [];


    /// <summary>The fonts whose signs are drawings: those of the books and of the newspaper.</summary>
    public const int BookDrawings = 744, NewsDrawings = 488;
    public const string DrawingHere = "(a drawing)";
    private static readonly PadReadingPart Free = new(string.Empty);

    public static PadReadingText Empty { get; } = new(PadWritingKind.Note, [], [], []);

    /// <summary>The build of a document; a schematic never opens the window.</summary>
    public static PadWritingKind KindOf(AreaReadingArtDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Subtype switch
        {
            WrittenSubtype.Book => PadWritingKind.Book, WrittenSubtype.Newspaper => document.Alternate ? PadWritingKind.OldNewspaper : PadWritingKind.Newspaper, WrittenSubtype.Telegram => PadWritingKind.Telegram,
            WrittenSubtype.Picture => PadWritingKind.Picture, WrittenSubtype.Plaque => PadWritingKind.Plaque, _ => PadWritingKind.Note,
        };
    }

    public static PadReadingText Of(AreaReadingArtDocument document)
    {
        var kind = KindOf(document);
        string[] header = [.. document.Header.Select(line => Decode(line.Text).Trim(' ', '[', ']', '\n', '\t'))];
        return kind switch
        {
            PadWritingKind.Note => new(kind, [], [], Tidy(Lines(Decode(document.Joined), PadLetter.Hand))),
            PadWritingKind.Telegram => new(kind, header, [], Tidy(Lines(Decode(document.Joined), PadLetter.Wire))),
            PadWritingKind.Newspaper or PadWritingKind.OldNewspaper => new(kind, header, Tidy(document.Body.Take(1).SelectMany(message => NewsParts(message, PadLetter.Headline))),
                Tidy([.. document.Body.Skip(1).SelectMany(message => NewsParts(message, PadLetter.News))])) { Fillers = FillersOf(document.Fillers) },
            PadWritingKind.Picture => Empty with { Kind = kind },
            PadWritingKind.Plaque => new(kind, [], [], Tidy(document.Body.SelectMany(message => Told(message with { Centred = true }, message.Text, PadLetter.Stone)))),
            _ => new(kind, [], [], Tidy(document.Body.SelectMany(message => Told(message, message.Text, PadLetter.Book)))),
        };
    }

    // A heading of the newspaper stands between two lines, which its font has for the underscore; a free line parts the news.
    private static IEnumerable<PadReadingPart> NewsParts(AreaReadingMessage message, PadLetter usual) => Told(message, message.Centred ? message.Text.Trim(' ', '_', '\n') : message.Text, usual).Prepend(Free);

    private static List<IReadOnlyList<PadReadingPart>> FillersOf(IReadOnlyList<AreaReadingMessage> messages)
    {
        var (groups, seen) = (new List<List<AreaReadingMessage>>(), new HashSet<AreaReadingMessage>());
        // They begin anew after the last one.
        foreach (var message in messages.TakeWhile(seen.Add)) if (message.Centred || groups.Count == 0) groups.Add([message]); else groups[^1].Add(message);
        return [.. groups.Select(group => Tidy(group.SelectMany(message => NewsParts(message, PadLetter.News))))];
    }

    private static IEnumerable<PadReadingPart> Told(AreaReadingMessage message, string text, PadLetter usual)
    {
        if (message.Font is BookDrawings or NewsDrawings) return text.Trim().Length == 0 ? [] : [Free, new(DrawingHere, Centred: true, usual, Picture: true), Free];
        var letter = PadLetters.Of(message.Font, usual);
        return Lines(letter == PadLetter.Title ? PadLetters.Titled(Decode(text)) : Decode(text), letter, message.Centred);
    }

    private static IEnumerable<PadReadingPart> Lines(string text, PadLetter letter, bool centred = false) => text.ReplaceLineEndings("\n").Split('\n').Select(line => new PadReadingPart(line, centred, letter));

    // At most one free line in a row, none at the ends. A tab is a space a line does not break at, so the indent of a paragraph stays.
    private static List<PadReadingPart> Tidy(IEnumerable<PadReadingPart> parts)
    {
        var tidy = new List<PadReadingPart>();
        foreach (var part in parts)
        {
            var text = part.Text.TrimEnd();
            if (text.Trim().Length > 0) tidy.Add(part with { Text = (part.Centred ? text.Trim() : text).Replace("\t", "\u00a0\u00a0\u00a0\u00a0", StringComparison.Ordinal) });
            else if (tidy.Count > 0 && tidy[^1].Text.Length > 0) tidy.Add(Free);
        }
        if (tidy.Count > 0 && tidy[^1].Text.Length == 0) tidy.RemoveAt(tidy.Count - 1);
        return tidy;
    }

    private static string Decode(string stored) => MesText.Decode(Encoding.Latin1.GetBytes(stored), AreaHoverIndex.TextProfile) is { Status: MesDecodeStatus.Decoded, Text: { } text } ? text : stored;
}
