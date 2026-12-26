using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-058: the menu's button windows in the original's look (docs/ui/original-windows.md; ledger MW1–MW8). The art is read once a
// module; without a game folder (the synthetic self-tests) the menu keeps its diagnostic window.
public partial class TerrainViewerApp
{
    private protected AreaMenuArtContent? _menuArtContent;
    private string? _menuArtModule;

    /// <summary>Gives the menu panel the current module's art, read on first use; nothing when it did not read.</summary>
    private void AttachMenuArt(AreaMainMenuPanel panel)
    {
        var module = _arguments?.ModulePath;
        // ARC-UI-2968: the note over the art menus is drawn in the original's text font (art 229), read once a module.
        panel.SetNoteFonts(TextFonts());
        if (_menuArtContent is not null && module == _menuArtModule) return;
        _menuArtModule = module;
        var started = Time.GetTicksMsec();
        _menuArtContent = SelfTestBootstrap || module is null ? AreaMenuArtContent.Empty("self-test: no game folder") : AreaMenuArtContent.Load(module);
        if (_menuArtContent.Font is null)
        {
            GD.Print($"ARC-UI-058 menu art not ready: {_menuArtContent.Detail}");
            return;
        }
        var backgrounds = new[] { AreaMenuArtLayout.MainArt, AreaMenuArtLayout.SinglePlayerArt, AreaMenuArtLayout.OptionsArt }
            .ToDictionary(number => number, number => (Texture2D)PremultipliedTexture(_menuArtContent.Art[number].Frames[0]));
        var art = _menuArtContent.Art;
        IReadOnlyList<Texture2D> Frames(int number) => [.. art[number].Frames.Select(frame => (Texture2D)PremultipliedTexture(frame))];
        // ARC-UI-070: the fonts drawn by the shared art-text draw in the original's blend (MW31).
        var font = new AreaArtFontFace(art[AreaMenuArtLayout.FontArt].Frames) { Strength = AreaMenuArtLayout.LetterStrength };
        panel.SetArt(backgrounds, font);
        // ARC-UI-061: the options controls' art (MW9, MW10).
        panel.SetControlArt(new AreaMenuControlArt(
            new[] { AreaMenuArtLayout.SliderArt, AreaMenuArtLayout.ListArt }.ToDictionary(number => number, number => Frames(number)[0]),
            Frames(AreaMenuArtLayout.BarArt)[0], Frames(AreaMenuArtLayout.LessArt), Frames(AreaMenuArtLayout.MoreArt),
            new AreaArtFontFace(art[AreaMenuArtLayout.LabelFontArt].Frames) { Strength = AreaMenuArtLayout.LetterStrength }, new AreaArtFontFace(art[AreaMenuArtLayout.ValueFontArt].Frames)));
        GD.Print($"ARC-UI-058 menu art ready {_menuArtContent.Detail}; glyphs={font.Frames.Count}; ms={Time.GetTicksMsec() - started}");
    }
}
