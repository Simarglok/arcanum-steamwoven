using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>Puts the launcher's font choices into force: the face of the HD text (<see cref="AreaHdText.Source"/>, ARC-UI-4283, ARC-UI-4332) and the fonts of the interface's places
/// (<see cref="AreaHdFontPlaces.Chosen"/>). Each is set when its choice changes: on the launcher, whose samples show it, and by Play, with no game window open. (ARC-UI-6554)</summary>
internal static class AreaHdFontsInForce
{
    private static HdTextFontChoice? _text;
    private static LauncherPlaceFonts? _places;

    /// <param name="trialEm">Another size of the text face, in original pixels: a smoke run's.</param>
    public static void Apply(HdTextFontChoice text, LauncherPlaceFonts places, double? trialEm = null)
    {
        if (!places.Equals(_places))
        {
            // A choice set from outside before the first one here (a self-test) is kept.
            if (_places is not null || AreaHdFontPlaces.Chosen.Count == 0) AreaHdFontPlaces.Chosen = places.Chosen;
            _places = places;
            if (!places.IsStandard) GD.Print($"ARC-UI-6554 HD fonts of the places: {places}");
        }
        if (_text == text) return;
        // A source set from outside (a self-test) is kept.
        if (_text is null && AreaHdText.Source is not null) { _text = text; return; }
        _text = text;
        AreaHdText.Original = text == HdTextFontChoice.OriginalFont;
        // The old HD font has no file: the text keeps the original's font and the source stays null, as without the file.
        var spec = AreaHdTextFontSpec.For(text);
        var data = spec is null ? null : AreaHdTextFont.ReadFile(spec);
        var em = trialEm ?? spec?.Em ?? 0;
        var font = data is null ? null : AreaHdTextFont.FromData(data, AreaHdTextFont.OriginalLineHeight, em, spec);
        AreaHdText.Source = font;
        GD.Print(font is null ? $"ARC-UI-4283 HD text font: {HdTextFontChoices.Label(text)}, " + (spec is null ? "no font file" : data is null ? "file missing" : "unreadable") + ", the original's font stays"
            : $"ARC-UI-4283 HD text font: {HdTextFontChoices.Label(text)} em={em:0.0} read ({data!.Length} bytes), drawn with the HD interface on");
    }
}
