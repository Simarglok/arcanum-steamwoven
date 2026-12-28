using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-156 (B27, B28): the original's text fonts (art 27 and 229; ARC-UI-124 art 230, the combat panel's number) for the message window, its hover text, the floating tooltip and
// the floaters, read once a module. Without a game folder (a self-test) or when the art did not read they are null and the users draw nothing
// (ARC-UI-3136: Godot's default font is a developer-only fallback, AreaFallbackLook).
public partial class TerrainViewerApp
{
    private AreaTextFontContent? _textFontContent;
    private string? _textFontModule;
    private AreaTextFonts? _textFonts;
    // ARC-UI-2968: a self-test with no game folder gives the users of the fonts a synthetic face for the length of one check.
    private protected AreaTextFonts? _textFontsForSelfTest;

    // ARC-UI-4332: the choice the font in AreaHdText.Source was made for (null: none made yet); a changed choice (the launcher's Play) makes the font again.
    private HdTextFontChoice? _hdTextFontMade;

    /// <summary>ARC-UI-4332: the choice in force: the launcher's stored line, or (smoke runs only) ARC_HD_TEXT_FONT=ID (alegreya, cantora, yrsa, gentium, grenze, old) or =off, which is the old HD font too.</summary>
    internal HdTextFontChoice HdTextFontChoiceNow()
    {
        if (_nativeSmoke && System.Environment.GetEnvironmentVariable("ARC_HD_TEXT_FONT") is { Length: > 0 } named)
            return named == "off" ? HdTextFontChoice.OldHdFont : HdTextFontChoices.TryParse(named, out var choice) ? choice : _launcherSettings.HdTextFont;
        return _launcherSettings.HdTextFont;
    }

    /// <summary>ARC-UI-4283, ARC-UI-4332: reads the HD text font of the choice (Alegreya SemiBold by default) once per choice; without its file, or for the old HD font, the text keeps the original's font (the source stays null).</summary>
    internal void EnsureHdTextFont()
    {
        if (!_gameSettings.HdInterface) return; // the original's fonts alone
        var choice = HdTextFontChoiceNow();
        if (_hdTextFontMade == choice) return;
        // A source set from outside (a self-test) is kept.
        if (_hdTextFontMade is null && AreaHdText.Source is not null) { _hdTextFontMade = choice; return; }
        _hdTextFontMade = choice;
        var spec = AreaHdTextFontSpec.For(choice);
        var data = spec is null ? null : AreaHdTextFont.ReadFile(spec);
        // A smoke run may measure another em (ARC_HD_TEXT_EM, original pixels) for the owner's size choice; a player's run never reads it.
        var em = spec is null ? 0 : _nativeSmoke && double.TryParse(System.Environment.GetEnvironmentVariable("ARC_HD_TEXT_EM"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var measured)
            ? measured : spec.Em;
        var font = data is null ? null : AreaHdTextFont.FromData(data, AreaHdTextFont.OriginalLineHeight, em, spec);
        AreaHdText.Source = font;
        GD.Print(font is null ? $"ARC-UI-4283 HD text font: {HdTextFontChoices.Label(choice)}, " + (spec is null ? "the old HD font" : data is null ? "file missing" : "unreadable") + ", the original's font stays"
            : $"ARC-UI-4283 HD text font: {HdTextFontChoices.Label(choice)} em={em:0.0} read ({data!.Length} bytes), drawn with the HD interface on");
    }

    /// <summary>The text fonts of the shown module, null without a game folder or when their art did not read.</summary>
    internal AreaTextFonts? TextFonts()
    {
        EnsureHdTextFont();
        if (_textFontsForSelfTest is { } synthetic) return synthetic;
        var module = _arguments?.ModulePath;
        if (SelfTestBootstrap || module is null) return null;
        if (_textFontContent is null || module != _textFontModule)
        {
            _textFontModule = module; _textFonts = null;
            _textFontContent = AreaTextFontContent.Load(module);
            GD.Print("ARC-DEV-156 text fonts " + _textFontContent.Detail);
            if (_textFontContent.ArtReady)
                _textFonts = new(new AreaArtFontFace(_textFontContent.Art[AreaTextFontLayout.TitleArt].Frames) { Strength = AreaTextFontLayout.TitleStrength },
                    new AreaArtFontFace(_textFontContent.Art[AreaTextFontLayout.TextArt].Frames),
                    _textFontContent.NumberArtReady ? new AreaArtFontFace(_textFontContent.Art[AreaTextFontLayout.NumberArt].Frames) : null)
                {
                    Roller = _textFontContent.RollerArtReady ? new AreaArtFontFace(_textFontContent.Art[AreaTextFontLayout.RollerArt].Frames) : null,
                    Bar = _textFontContent.BarArtReady ? new AreaArtFontFace(_textFontContent.Art[AreaTextFontLayout.BarArt].Frames) : null,
                    Rating = _textFontContent.RatingArtReady ? new AreaArtFontFace(_textFontContent.Art[AreaTextFontLayout.RatingArt].Frames) : null,
                };
            if (_textFonts is { } made) GD.Print($"ARC-DEV-156 text fonts line heights title={made.TitleLineHeight} text={made.TextLineHeight}");
        }
        return _textFonts;
    }
}
