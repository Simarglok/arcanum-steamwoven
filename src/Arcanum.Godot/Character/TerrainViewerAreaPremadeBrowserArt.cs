using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-066: the pre-made character browser (window 13) in the original's look (docs/ui/original-windows.md; ledger MW17–MW21, MW26). The art
// and tables are read once a module, each hero's large portrait on its first showing; without a game folder (the synthetic self-tests)
// or for a hero that did not read the browser keeps its diagnostic window.
public partial class TerrainViewerApp
{
    private protected AreaPremadeBrowserArtContent? _premadeArtContent;
    private string? _premadeArtModule;
    private readonly Dictionary<int, Texture2D?> _premadePortraits = [];

    /// <summary>Gives the menu panel the current module's browser art, read on first use; nothing when it did not read.</summary>
    private void AttachPremadeBrowserArt(AreaMainMenuPanel panel)
    {
        var module = _arguments?.ModulePath;
        if (_premadeArtContent is not null && module == _premadeArtModule) return;
        _premadeArtModule = module;
        _premadePortraits.Clear();
        var started = Time.GetTicksMsec();
        _premadeArtContent = SelfTestBootstrap || module is null ? AreaPremadeBrowserArtContent.Empty("self-test: no game folder") : AreaPremadeBrowserArtContent.Load(module);
        if (_premadeArtContent.TextFont is null || _premadeArtContent.NameFont is null)
        {
            GD.Print($"ARC-UI-066 browser art not ready: {_premadeArtContent.Detail}");
            return;
        }
        var art = _premadeArtContent.Art;
        // ARC-UI-068: the new-character window's art comes with the same read.
        var frames = AreaPremadeBrowserArtContent.AllArtNumbers.Where(number => number is not (AreaPremadeBrowserArtLayout.TextFontArt or AreaPremadeBrowserArtLayout.NameFontArt)
                && !AreaMessageLayout.MenuArtNumbers.Contains(number) && art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready)
            .ToDictionary(number => number, number => art[number].Frames.Select(frame => (Texture2D)PremultipliedTexture(frame)).ToArray());
        // ARC-UI-070: the fonts drawn by the shared art-text draw (MW31).
        panel.SetPremadeArt(frames, new(new AreaArtFontFace(art[AreaPremadeBrowserArtLayout.TextFontArt].Frames),
                new AreaArtFontFace(art[AreaPremadeBrowserArtLayout.NameFontArt].Frames) { Strength = AreaTextFontLayout.TitleStrength }),
            _premadeArtContent.ArtReady, _premadeArtContent.NewCharacterArtReady, _premadeArtContent.ShopArtReady);
        // ARC-UI-3120: the message window's arts (its background and the entries' icons) as the game bar's window draws them (not premultiplied: the view blends plainly).
        panel.SetMessageArt(AreaMessageLayout.MenuArtNumbers.Where(number => art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready && load.Frames.Count > 0)
            .ToDictionary(number => number, number => art[number].Frames.Select(frame => InterfaceHd.Texture(frame)).ToArray()));
        GD.Print($"ARC-UI-066 browser art ready {_premadeArtContent.Detail}; browser={_premadeArtContent.ArtReady} new-character={_premadeArtContent.NewCharacterArtReady} "
            + $"shop={_premadeArtContent.ShopArtReady}; "
            + $"ms={Time.GetTicksMsec() - started}");
    }

    /// <summary>The browsed hero in the browser's art with its large portrait (null when it did not read), or null when the art or the
    /// hero is not ready.</summary>
    private AreaPremadeBrowserView? BrowsedHeroArt(int index, out Texture2D? portrait)
    {
        portrait = null;
        if (_premadeArtContent is not { ArtReady: true } content || content.View(index, MainMenuHero(index)) is not { } view) return null;
        portrait = CharacterPortrait(content, view.Portrait);
        return view;
    }

    /// <summary>ARC-UI-068: the new character in its window's art with its large portrait, or null when the art or the character is not
    /// ready (the window then keeps its diagnostic look).</summary>
    private AreaNewCharacterView? NewCharacterArt(AreaNewCharacter creation, out Texture2D? portrait)
    {
        portrait = null;
        if (_premadeArtContent is not { NewCharacterArtReady: true } content) return null;
        if (content.NewCharacterView(creation) is not { } view)
        {
            GD.Print($"ARC-UI-068 new-character art not drawn: the character or its stats did not read ({creation.Race} {creation.Gender} background {creation.Background})");
            return null;
        }
        portrait = CharacterPortrait(content, view.Character.Portrait);
        return view;
    }

    /// <summary>A large portrait, read and decoded on its first showing (null when it does not read).</summary>
    private Texture2D? CharacterPortrait(AreaPremadeBrowserArtContent content, int id)
    {
        if (_premadePortraits.TryGetValue(id, out var portrait)) return portrait;
        var file = content.Portrait(_arguments!.ModulePath, id);
        portrait = PortraitHd.Texture(file); // ARC-UI-2865: draws the pack's HD portrait when the HD setting is on
        GD.Print($"ARC-UI-066 character portrait {id}: {file.Status} {file.Detail} decoded={portrait is not null}");
        return _premadePortraits[id] = portrait;
    }
}

