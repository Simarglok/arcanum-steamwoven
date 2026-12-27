using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-075: the character sheet's original look (docs/ui/original-windows.md; ledger CHW1–CHW9). The window's interface art and texts are read
// once a module; without a game folder (the synthetic self-tests) or when an art does not read the sheet keeps its diagnostic look.
public partial class TerrainViewerApp
{
    private protected AreaCharacterSheetArtContent? _sheetArtContent;
    private string? _sheetArtModule;
    private readonly HashSet<AreaCharacterSheetPanel> _sheetArtPanels = [];
    private SheetArtLook? _sheetArtLook;

    /// <summary>ARC-DEV-369: the sheet's art made into textures once a module, so a panel made later (or a warm-up before any panel exists) takes them as they are.</summary>
    private sealed record SheetArtLook(Dictionary<int, Texture2D[]> Frames, AreaCharacterSheetFonts Fonts, AreaCharacterSheetTexts Texts, (int X, int Y)[] Hots, bool Pages, bool Spells, bool Schemes);

    /// <summary>The arts the sheet look turns into textures: the window's own, without its bitmap fonts (those stay frames).</summary>
    private static IEnumerable<AreaInterfaceArtLoad> SheetLookLoads(AreaCharacterSheetArtContent content) =>
        AreaCharacterSheetArtLayout.AllArtNumbers.Where(number => content.Art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready
                && load.Frames.Count > 0 && number is not (AreaCharacterSheetArtLayout.LabelFontArt or AreaCharacterSheetArtLayout.FlareFontArt or AreaCharacterSheetArtLayout.CloisterFontArt
                    or AreaCharacterSheetPagesLayout.IconsFontArt or AreaCharacterSheetPagesLayout.NickFontArt or AreaCharacterSheetPagesLayout.GarmondFontArt
                    or AreaCharacterSheetSpellsLayout.LevelFontArt))
            .Select(number => content.Art[number]);

    /// <summary>The current module's sheet look, read on first use; null when the art did not read (the sheet then keeps its diagnostic look).</summary>
    private SheetArtLook? SheetArtLookOfModule()
    {
        var module = _arguments?.ModulePath;
        if (_sheetArtContent is not null && module == _sheetArtModule) return _sheetArtLook;
        _sheetArtModule = module; _sheetArtLook = null; _sheetArtPanels.Clear();
        var started = Time.GetTicksMsec();
        _sheetArtContent = SelfTestBootstrap || module is null ? AreaCharacterSheetArtContent.Empty("self-test: no game folder")
            : WarmedWindowArt(module, slots => slots.Sheet) ?? AreaCharacterSheetArtContent.Load(module);
        if (!_sheetArtContent.ArtReady)
        {
            GD.Print($"ARC-UI-075 sheet art not ready: {_sheetArtContent.Detail}");
            return null;
        }
        var art = _sheetArtContent.Art;
        var frames = SheetLookLoads(_sheetArtContent).ToDictionary(load => load.Number, load => load.Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray());
        var pages = _sheetArtContent.PagesReady;
        var spells = _sheetArtContent.SpellsReady;
        var schemes = _sheetArtContent.SchemesReady;
        AreaArtFontFace? PageFont(int number) => pages ? new(art[number].Frames) : null;
        var fonts = new AreaCharacterSheetFonts(new(art[AreaCharacterSheetArtLayout.LabelFontArt].Frames) { Strength = AreaTextFontLayout.TitleStrength }, new(art[AreaCharacterSheetArtLayout.FlareFontArt].Frames),
            new(art[AreaCharacterSheetArtLayout.CloisterFontArt].Frames), PageFont(AreaCharacterSheetPagesLayout.IconsFontArt),
            PageFont(AreaCharacterSheetPagesLayout.NickFontArt), PageFont(AreaCharacterSheetPagesLayout.GarmondFontArt),
            spells ? new(art[AreaCharacterSheetSpellsLayout.LevelFontArt].Frames) : null);
        var hots = art[AreaCharacterSheetArtLayout.AlignmentArt].Frames.Select(frame => (frame.HotX, frame.HotY)).ToArray();
        GD.Print($"ARC-UI-075 sheet art ready {_sheetArtContent.Detail}; ARC-UI-076 pages art ready={pages}; ARC-UI-077 spells art ready={spells}; ARC-UI-1742 schemes art ready={schemes}; ms={Time.GetTicksMsec() - started}");
        return _sheetArtLook = new(frames, fonts, _sheetArtContent.Texts, hots, pages, spells, schemes);
    }

    /// <summary>Gives the sheet panel the current module's art, read on first use; nothing when it did not read.</summary>
    private void AttachSheetArt(AreaCharacterSheetPanel panel)
    {
        // ARC-UI-147: the character editor of the new-character flow takes the same art as the in-game sheet and the NPC sheet, so each panel is remembered.
        if (SheetArtLookOfModule() is not { } look || !_sheetArtPanels.Add(panel)) return;
        panel.SetArt(look.Frames, look.Fonts, look.Texts, look.Hots, look.Pages, look.Spells, look.Schemes);
    }

    /// <summary>The hero's portrait for the sheet's slot (the stored portrait's small image), or null for none or one that did not read.</summary>
    private Texture2D? SheetPortrait()
    {
        if (_areaSession?.QueryHero() is not { Portrait: > 0 } hero) return null;
        LoadPortraits([hero.Portrait]);
        return PortraitTexture(hero.Portrait);
    }

    /// <summary>The pointer over a part of the sheet writes that part's text to the message window (the exe's 0x550750, type 6); leaving takes it
    /// away. A refusal is a message (type 4).</summary>
    private void SheetHoverEntry(AreaMessageEntry? entry)
    {
        if (entry is not null) PostMessage(entry, "sheet hover");
        else { _messageLog.ClearHover(); _gameBarPanel?.MessageLog.Render(); }
    }

    /// <summary>ARC-UI-077: the spells page's hover entry for a spell 0..79: the spell hint the hotkey bar shows (the college's icon, the name, the
    /// minimum willpower, the cost with the maintenance, the description), or null without the game bar's texts (the page then writes the name).</summary>
    private AreaMessageEntry? SheetSpellEntry(int spell)
    {
        if (_gameBarContent is not { } content || _areaSession is null) return null;
        AdoptSpellData();
        // The hover writes the entry again on every pointer move (ML2): it is built once a spell and session revision.
        var key = (_areaSession.Version.Revision, _spellData);
        if (_sheetSpellEntryKey != key) { _sheetSpellEntries.Clear(); _sheetSpellEntryKey = key; }
        if (_sheetSpellEntries.TryGetValue(spell, out var known)) return known;
        var data = _spellData?.Data;
        return _sheetSpellEntries[spell] = AreaHoverDescriptions.SpellHint(spell, AreaHoverDescriptions.SpellRow(_areaSession, data, spell), data, content.Texts);
    }

    private readonly Dictionary<int, AreaMessageEntry> _sheetSpellEntries = [];
    private (long Revision, AreaSpellDataLoad? Data) _sheetSpellEntryKey;

    /// <summary>ARC-UI-078: the text of a + or − press. The art look shows the original's <c>charedit.mes</c> refusal (17..39, <see cref="AreaSheetRefusals"/>)
    /// in the message window and nothing for a success or a silent refusal (empty); the diagnostic window keeps the project's words.</summary>
    private string SheetPressText(AreaSheetPage page, bool spend, Arcanum.Session.SessionPointResult result, string project,
        Arcanum.Simulation.Character.CharacterStat? pressed = null) =>
        _sheetPanel is { ArtMode: true } && _sheetArtContent is { ArtReady: true } content
            ? AreaSheetRefusals.Message(content.Texts, page, spend, result, project, pressed) ?? string.Empty : project;

    private void SheetHover(string? text)
    {
        if (text is not null) PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, text), "sheet hover");
        else { _messageLog.ClearHover(); _gameBarPanel?.MessageLog.Render(); }
    }
}
