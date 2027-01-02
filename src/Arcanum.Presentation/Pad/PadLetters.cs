namespace Arcanum.Presentation.Pad;

/// <summary>The letters a text is set in: those of the interface, usual and heavy, and those of the kinds of writing (docs/ui/console-interface/writing-fonts.md).</summary>
public enum PadLetter { Interface, Name, Book, Title, Hand, News, Headline, Narrow, Masthead, OldMasthead, Wire, Office, Stone }

/// <summary>How wide a text is in some letters, at the size it is drawn, in units of 1920 × 1080.</summary>
public delegate double PadLetterMeasure(string text, double size, PadLetter letter);

/// <summary>The font of some letters of a writing.</summary>
/// <param name="Weight">On the weight axis of the font; null: it has none.</param>
/// <param name="Grow">How much larger they are than those of the interface at the same size, so that small letters are as high.</param>
/// <param name="Lead">How much further their lines stand apart.</param>
/// <param name="Kerned">Off for the hand, whose kerning puts a full stop under the letter before it.</param>
public sealed record PadLetterFont(AreaHdFontFile File, int? Weight = null, double Grow = 1, double Lead = 1, bool Kerned = true);

/// <summary>The free fonts nearest to those of the original, by the number of the original's font in the markup of a writing. What a font lacks comes from that of the interface.</summary>
public static class PadLetters
{
    public static AreaHdFontFile Anton { get; } = new("anton", "Anton-Regular.ttf", "anton-regular.bin");
    public static AreaHdFontFile Besley { get; } = new("besley", "Besley[wght].ttf", "besley-wght.bin");
    public static AreaHdFontFile CourierPrime { get; } = new("courierprime", "CourierPrime-Regular.ttf", "courierprime-regular.bin");
    public static AreaHdFontFile Gelasio { get; } = new("gelasio", "Gelasio[wght].ttf", "gelasio-wght.bin");
    public static AreaHdFontFile LeagueGothic { get; } = new("leaguegothic", "LeagueGothic[wdth].ttf", "leaguegothic-wdth.bin");
    public static AreaHdFontFile ManufacturingConsent { get; } = new("manufacturingconsent", "ManufacturingConsent-Regular.ttf", "manufacturingconsent-regular.bin");
    public static AreaHdFontFile MarckScript { get; } = new("marckscript", "MarckScript-Regular.ttf", "marckscript-regular.bin");
    public static AreaHdFontFile Smythe { get; } = new("smythe", "Smythe-Regular.ttf", "smythe-regular.bin");

    /// <summary>The fonts of the writings; the letters of the interface are not among them. Two are heavier than in the prototype (540), as a browser draws thicker strokes.</summary>
    public static IReadOnlyDictionary<PadLetter, PadLetterFont> Fonts { get; } = new Dictionary<PadLetter, PadLetterFont>
    {
        [PadLetter.Book] = new(AreaHdFontPlaces.FellDoublePica, Grow: 1.06), [PadLetter.Title] = new(ManufacturingConsent, Grow: 1.32), [PadLetter.Hand] = new(MarckScript, Grow: 1.22, Lead: 1.03, Kerned: false),
        [PadLetter.News] = new(AreaHdFontPlaces.EbGaramond, 590, 1.04), [PadLetter.Headline] = new(Anton), [PadLetter.Narrow] = new(LeagueGothic, Grow: 1.2), [PadLetter.Masthead] = new(Gelasio, 400),
        [PadLetter.OldMasthead] = new(Smythe, Grow: 1.16), [PadLetter.Wire] = new(CourierPrime, Grow: 1.15), [PadLetter.Office] = new(Besley, 900), [PadLetter.Stone] = new(AreaHdFontPlaces.EbGaramond, 620, 1.12),
    };

    /// <summary>The letters for a font the markup names; <paramref name="usual"/> for one that has none of its own here, and for none.</summary>
    public static PadLetter Of(int art, PadLetter usual) => art switch
    {
        37 => PadLetter.Book, 171 => PadLetter.Title, 497 => PadLetter.Hand, 481 or 482 or 483 => PadLetter.News, 490 => PadLetter.Headline, 485 or 492 => PadLetter.Narrow, 484 => PadLetter.Masthead,
        815 => PadLetter.OldMasthead, 480 => PadLetter.Wire, 479 => PadLetter.Office, 28 => PadLetter.Stone, _ => usual
    };

    /// <summary>From one line to the next, as a part of the size.</summary>
    public static double Pitch(PadLetter letter) => PadPicture.LinePitch * (Fonts.GetValueOrDefault(letter)?.Lead ?? 1);

    /// <summary>Words in capitals alone as black letters are set: small, with a capital at the beginning of each word. Roman numbers stay, and after a figure nothing is a beginning (1st).</summary>
    public static string Titled(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Any(char.IsLower)) return text;
        var (letters, from) = (text.ToCharArray(), 0);
        for (var i = 0; i <= letters.Length; i++)
        {
            if (i < letters.Length && !char.IsWhiteSpace(letters[i]) && letters[i] != '-') continue;
            if (!Roman(string.Concat(text[from..i].Where(char.IsLetter))))
                for (var (at, begun) = (from, false); at < i; at++) { if (begun) letters[at] = char.ToLowerInvariant(letters[at]); begun |= char.IsLetterOrDigit(letters[at]); }
            from = i + 1;
        }
        return new(letters);
    }

    private static bool Roman(string word) => word.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(word, "^(XC|XL|L?X{0,3})(IX|IV|V?I{0,3})$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}
