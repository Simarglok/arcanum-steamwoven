using System.Text;
using Arcanum.Data.Messages;
using Arcanum.Data.Written;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>One paragraph of a document on the plain sheet. An empty text is a free line.</summary>
/// <param name="Picture">A drawing stands here in the original's picture.</param>
public sealed record PadReadingPart(string Text, bool Centred = false, bool Heavy = false, bool Picture = false);

/// <summary>
/// A document as plain text: every word of it in its order, without the place it has in the original's picture. What only draws there goes: the letters of an art font whose signs are
/// drawings, the ornaments around a heading, rows of empty lines.
/// </summary>
/// <param name="Heading">The name the document gives itself, such as a newspaper's; empty when it has none.</param>
public sealed record PadReadingText(string Heading, IReadOnlyList<PadReadingPart> Parts)
{
    /// <summary>The fonts whose signs are drawings: those of the books and of the newspaper.</summary>
    public const int BookDrawings = 744, NewsDrawings = 488;
    public const string DrawingHere = "(a drawing)";
    // A longer centred text is a verse or an inscription, not a heading.
    private const int LongestHeading = 60;
    // The form of a telegram: the office and the service, which head it. The rest is small print.
    private const int Office = 5, Service = 6;
    private static readonly PadReadingPart Free = new(string.Empty);

    public static PadReadingText Empty { get; } = new(string.Empty, []);

    /// <param name="fillers">How many of a newspaper's filler messages the original's picture has room for.</param>
    public static PadReadingText Of(AreaReadingArtDocument document, int fillers)
    {
        ArgumentNullException.ThrowIfNull(document);
        string[] header = [.. document.Header.Select(line => Decode(line.Text).Trim(' ', '[', ']', '\n', '\t'))];
        return document.Subtype switch
        {
            WrittenSubtype.Note => new(string.Empty, Tidy(Lines(Decode(document.Joined)))),
            WrittenSubtype.Telegram => new(string.Join(' ', header.Where((line, i) => i is Office or Service && line.Length > 0)),
                Tidy([.. Lines(Decode(document.Joined)), Free, .. header.Where((line, i) => i is not (Office or Service) && line.Length > 0).Select(line => new PadReadingPart(line))])),
            WrittenSubtype.Newspaper => new(header.ElementAtOrDefault(1) ?? string.Empty,
                Tidy([new(string.Join(" · ", header.Where((line, i) => i != 1 && line.Length > 0).Distinct()), Centred: true), Free, .. document.Body.Concat(document.Fillers.Take(fillers)).SelectMany(NewsParts)])),
            WrittenSubtype.Picture => Empty,
            _ => new(string.Empty, Tidy(document.Body.SelectMany(message => Told(message, message.Text)))),
        };
    }

    // A heading of the newspaper stands between two lines, which its font has for the underscore; a free line parts the news.
    private static IEnumerable<PadReadingPart> NewsParts(AreaReadingMessage message) => message.Centred ? Told(message, message.Text.Trim(' ', '_', '\n')).Prepend(Free) : Told(message, message.Text);

    private static IEnumerable<PadReadingPart> Told(AreaReadingMessage message, string text)
    {
        if (message.Font is BookDrawings or NewsDrawings) return text.Trim().Length == 0 ? [] : [Free, new(DrawingHere, Centred: true, Picture: true), Free];
        return Lines(Decode(text), message.Centred, message.Centred && text.Trim().Length <= LongestHeading);
    }

    private static IEnumerable<PadReadingPart> Lines(string text, bool centred = false, bool heavy = false) => text.ReplaceLineEndings("\n").Split('\n').Select(line => new PadReadingPart(line, centred, heavy));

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
