namespace Arcanum.Session.Launcher;

/// <summary>ARC-UI-4332: which font draws the text of the original's interface font Flare12 (art 229) while the HD interface is on: one of the five free-licensed faces of the
/// #4246 pilot, or the previous HD drawing of Flare12 (<see cref="OldHdFont"/>, the pack's redrawn bitmap font), or the original's own frames (<see cref="OriginalFont"/>, ARC-UI-6532). Alegreya SemiBold is the default (owner, 2026-12-08).</summary>
public enum HdTextFontChoice { Alegreya, CantoraOne, YrsaSemiBold, GentiumBookPlusBold, GrenzeSemiBold, OldHdFont, OriginalFont }

/// <summary>The stored names and the screen names of <see cref="HdTextFontChoice"/>; an unknown stored name has no choice (the reader falls back to the default).</summary>
public static class HdTextFontChoices
{
    public const HdTextFontChoice Default = HdTextFontChoice.Alegreya;

    /// <summary>The value of the <c>hdTextFont</c> key of the launcher line.</summary>
    public static string Name(HdTextFontChoice choice) => choice switch
    {
        HdTextFontChoice.Alegreya => "alegreya",
        HdTextFontChoice.CantoraOne => "cantora",
        HdTextFontChoice.YrsaSemiBold => "yrsa",
        HdTextFontChoice.GentiumBookPlusBold => "gentium",
        HdTextFontChoice.GrenzeSemiBold => "grenze",
        HdTextFontChoice.OldHdFont => "old",
        HdTextFontChoice.OriginalFont => "original",
        _ => throw new ArgumentOutOfRangeException(nameof(choice)),
    };

    /// <summary>The label of the launcher row's button.</summary>
    public static string Label(HdTextFontChoice choice) => choice switch
    {
        HdTextFontChoice.Alegreya => "Alegreya SemiBold",
        HdTextFontChoice.CantoraOne => "Cantora One",
        HdTextFontChoice.YrsaSemiBold => "Yrsa SemiBold",
        HdTextFontChoice.GentiumBookPlusBold => "Gentium Book Plus Bold",
        HdTextFontChoice.GrenzeSemiBold => "Grenze SemiBold",
        HdTextFontChoice.OldHdFont => "Old HD font",
        HdTextFontChoice.OriginalFont => "Original font",
        _ => throw new ArgumentOutOfRangeException(nameof(choice)),
    };

    public static bool TryParse(string? name, out HdTextFontChoice choice)
    {
        foreach (var candidate in Enum.GetValues<HdTextFontChoice>())
            if (name == Name(candidate)) { choice = candidate; return true; }
        choice = Default;
        return false;
    }
}
