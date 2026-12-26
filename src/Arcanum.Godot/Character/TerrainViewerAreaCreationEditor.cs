using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-034 (N10b slice 3): the character editor in creation mode, the original's window 14 that the new-character window's Accept
// opens (ledger CM1–CM8). It is the character sheet in its creation mode (AreaCharacterSheetPanel with Accept and Cancel) above the
// main menu's backdrop, over a draft session of the new character (AreaCreationEditor): the stats, skills, spells and tech pages' + and −
// spend the five starting points and take them back down to the sheet the editor opened on. Accept (or Return) opens the opening shop
// (ARC-UI-036, window 15), whose Accept starts the game with the presses replayed on the real session and whose Back shows this
// editor again on the same draft; Cancel (or Escape) goes back to
// the new-character window, which starts a new character as the original's does. The menu owns the keys; the pages' buttons take
// the pointer.
public partial class TerrainViewerApp
{
    private protected AreaCharacterSheetPanel? _editorPanel;
    private int _editorCollege;

    /// <summary>ARC-UI-147: the editor can be drawn in the original's look: the strips and buttons it shares with the opening shop and the
    /// character sheet's art read (without a game folder, the self-tests', both stay off and the editor keeps its diagnostic panel).</summary>
    private bool CharacterEditorArtReady => _mainMenu is { Window: AreaMenuWindow.CharacterEditor, QuitPending: false, Editor: { Disposed: false } } && _mainMenuPanel is { ShopArtSet: true }
        && SheetArtLookOfModule() is not null;

    /// <summary>A draft session of <paramref name="creation"/>: made as the start makes the new character's session (the scene's
    /// new-game recipe, the window's name and background); null with the reason when it cannot be made.</summary>
    private GameSessionOwner? MakeCreationDraft(AreaNewCharacter creation, out string? refused)
    {
        refused = null;
        if (creation.Hero(out var why) is not { Status: AreaHeroStatus.Ready } hero) { refused = "the new character cannot be made (" + why + ")"; return null; }
        if (_newGameRecipe is not { } recipe) { refused = "this scene has no new-game start to make the character's session from"; return null; }
        var created = AreaTransitionCoordinator.CreateSession(recipe.Clock, Guid.NewGuid(), recipe.Module, recipe.Spawn, recipe.RuntimeMap, hero, recipe.Reputations);
        if (created.Owner is not { } draft) { refused = $"the session was not created ({created.Failure})"; return null; }
        if (creation.ApplyChoices(draft, hero.Effects ?? (_ => null)) is { } choices) { draft.Dispose(); refused = choices; return null; }
        return draft;
    }

    /// <summary>Shows the editor while the menu is at window 14 (rebuilt from the draft after every change), hides it otherwise.</summary>
    private void RenderCharacterEditor()
    {
        if (_mainMenu is not { Window: AreaMenuWindow.CharacterEditor, QuitPending: false, Editor: { Disposed: false } editor } menu) { CloseCharacterEditor(); return; }
        if (editor.Sheet() is not { } view) { CloseCharacterEditor(); return; }
        if (_editorPanel is null)
        {
            _editorPanel = new AreaCharacterSheetPanel(creation: true); AddChild(_editorPanel);
            // ARC-UI-147: only with the strips and buttons it shares with the shop (an editor whose strips did not read keeps the diagnostic panel).
            if (CharacterEditorArtReady) AttachSheetArt(_editorPanel);
            SyncShopKit(); // ARC-UI-3041: the editor's sheet follows the screen's kit body from its first draw on
            _editorPanel.SpellEntry = EditorSpellEntry;
            _editorPanel.HeldStepAlternates = () => GameRules.For(_ruleMode).Interface.HeldDegreeStepAlternates;
            _editorPanel.HeldListPressRepeats = () => GameRules.For(_ruleMode).Interface.HeldListPressRepeats;
            _editorPanel.SoundRequested += id => PlayBarSound(id, "editor button");
            // ARC-UI-3120: the sheet's hover texts and refusals are posts to the menu's bottom message window, as the in-game sheet's are posts to the game's (CHW8, ML2).
            _editorPanel.HoverTextRequested += text => MenuHover(text is null ? null : AreaMessageEntry.Text(AreaMessageKind.Hover, text));
            _editorPanel.HoverEntryRequested += MenuHover;
            _editorPanel.MessageRequested += text => MenuPost(AreaMessageEntry.Text(AreaMessageKind.Message, text), "editor message");
            _editorPanel.AcceptRequested += () => MainMenuCommand(() => _mainMenu!.Accept());
            _editorPanel.CloseRequested += () => MainMenuCommand(() => { _mainMenu!.Back(); return AreaMenuCommand.Nothing; });
            _editorPanel.StatSpendRequested += row => PressEditor(e => EditorPress(e.PressStat(row, spend: true), AreaSheetPage.Stat, true, row >= 2 ? AreaStatsPage.StatOrder[row - 2] : null), $"stat spend row={row}");
            _editorPanel.StatRefundRequested += row => PressEditor(e => EditorPress(e.PressStat(row, spend: false), AreaSheetPage.Stat, false, row >= 2 ? AreaStatsPage.StatOrder[row - 2] : null), $"stat refund row={row}");
            _editorPanel.SkillSpendRequested += row => PressEditor(e => EditorPress(e.PressSkill(row, spend: true), AreaSheetPage.Skill, true), $"skill spend row={row}");
            _editorPanel.SkillRefundRequested += row => PressEditor(e => EditorPress(e.PressSkill(row, spend: false), AreaSheetPage.Skill, false), $"skill refund row={row}");
            _editorPanel.TechSpendRequested += discipline => PressEditor(e => EditorPress(AreaTechPage.Press(e.PressTech(discipline, spend: true), true), AreaSheetPage.Tech, true), $"tech spend discipline={discipline}");
            _editorPanel.TechRefundRequested += discipline => PressEditor(e => EditorPress(AreaTechPage.Press(e.PressTech(discipline, spend: false), false), AreaSheetPage.Tech, false), $"tech refund discipline={discipline}");
            _editorPanel.SpellLearnRequested += college => PressEditor(e => EditorPress(e.PressSpell(college, learn: true, _spellData?.Data), AreaSheetPage.Spell, true), $"spell learn college={college}");
            _editorPanel.SpellUnlearnRequested += college => PressEditor(e => EditorPress(e.PressSpell(college, learn: false, _spellData?.Data), AreaSheetPage.Spell, false), $"spell unlearn college={college}");
            _editorPanel.SchemeChosen += scheme => PressEditor(e => EditorSchemePress(e.PressScheme(scheme), scheme), $"scheme choose scheme={scheme}");
            _editorPanel.CollegeSelected += college =>
            {
                if (college is < 0 or >= AreaSpellsPage.Colleges) return;
                _editorCollege = college; if (_mainMenu is not null) _mainMenu.Notice = null; RenderMainMenu();
            };
        }
        AdoptSkillTexts(); AdoptSpellData();
        // ARC-UI-147: the draft hero's portrait in the sheet's slot (the stored portrait's small image, as the in-game sheet's).
        _editorPanel.SetPortrait(_editorPanel.ArtMode && editor.Draft.QueryHero() is { Portrait: > 0 } hero ? EditorPortrait(hero.Portrait) : null);
        var skills = editor.Skills(_skillTexts?.Texts, AreaHoverIndex.TextProfile);
        var spells = editor.Spells(_spellData?.Data, _editorCollege);
        // ARC-UI-1792: the scheme page (the original look only: it needs the name files and the page art).
        var schemes = _sheetArtContent is { ArtReady: true } content ? editor.Schemes(content.Texts) : null;
        if (!_editorPanel.IsOpen) _editorPanel.Open(view, skills, spells, editor.Stats(), AreaTechPage.Build(editor.Draft), schemes);
        else _editorPanel.Render(view, skills, spells, editor.Stats(), AreaTechPage.Build(editor.Draft), schemes);
        // ARC-UI-3120: in the original's look the note stays at the menu's top; the message window is only for the sheet's own refusals.
        if (menu.Notice is { } notice) _editorPanel.ShowSkillMessage(notice, _editorPanel.ArtMode ? string.Empty : null);
        // The controller's rows (Accept, Cancel) as the menu's other windows highlight theirs.
        _editorPanel.ShowCreationFocus(menu.Focus);
    }

    /// <summary>ARC-UI-3120 (ledger CHW8, ML2, MW32): posts an entry to the message window of the menu's bottom strip (the editor's and the opening shop's):
    /// a refusal is a stored type-4 message with its sound, a hover text is shown only more than 3 s after the last stored entry. Nothing without the window.</summary>
    private void MenuPost(AreaMessageEntry entry, string what)
    {
        if (_mainMenuPanel is not { MessageWindowShownForSelfTest: true } panel) return;
        var post = panel.MessageLog.Post(entry, MessageLogNow);
        if (post.Sound is { } sound) PlayInterfaceSound(sound, what);
        panel.RenderMessageWindow();
    }

    /// <summary>ARC-UI-3155 (ledger ML10): a successful + or − press of the editor blanks the menu's message window as the original does after the editor's refresh (the original's clear); the history stays.</summary>
    private void MenuBlank()
    {
        if (_mainMenuPanel is not { MessageWindowShownForSelfTest: true } panel) return;
        panel.MessageLog.Blank();
        panel.RenderMessageWindow();
    }

    /// <summary>ARC-UI-3120: a hover text or entry written to the menu's message window; null: the pointer left the button, so the text area goes black and the history stays (ARC-UI-3155, ML10).</summary>
    private void MenuHover(AreaMessageEntry? entry)
    {
        if (entry is not null) { MenuPost(entry, "menu hover"); return; }
        if (_mainMenuPanel is not { MessageWindowShownForSelfTest: true } panel) return;
        panel.MessageLog.Blank();
        panel.RenderMessageWindow();
    }

    /// <summary>ARC-UI-3120 (ledger MW32): the pointer entering the Accept or Back art button of the editor and the opening shop posts its hint: <c>MainMenu.mes</c> 6999 as the title,
    /// a new line and the hint (7003 Accept, 7002 Back), type 6; leaving it blanks the window. With no title text (6999 missing) nothing is posted.</summary>
    private void MenuButtonHover(AreaShopArtButton? button)
    {
        if (button is not { } hovered || _mainMenu is not { } menu) { MenuHover(null); return; }
        if (menu.Texts.Original(AreaMainMenuTexts.ButtonHintTitle) is not { } title || menu.Texts.Original(AreaShopArtLayout.Hint(hovered)) is not { } hint) return;
        MenuPost(AreaMessageEntry.Text(AreaMessageKind.Hover, title + "\n" + hint), "menu button hint");
    }

    private AreaGameBarTexts? _editorBarTexts;
    private string? _editorBarTextsModule;
    private readonly Dictionary<int, AreaMessageEntry> _editorSpellEntries = [];
    private (GameSessionOwner? Draft, long Revision, AreaSpellDataLoad? Data) _editorSpellEntryKey;

    /// <summary>ARC-UI-3231 (the in-game spell hint, SG2, ledger CHW22): the editor's spells page hover is the spell hint of the game (the college's icon, the name, the minimum willpower,
    /// the cost with the maintenance, the description) over the draft hero; the texts are <c>intgame.mes</c> read without the bars' art (once a module). Null without
    /// the original look or the draft: the page then writes the spell's name.</summary>
    private AreaMessageEntry? EditorSpellEntry(int spell)
    {
        if (_mainMenu is not { Editor: { Disposed: false } editor } || _editorPanel is not { ArtMode: true }) return null;
        var module = _arguments?.ModulePath;
        if (module is null || SelfTestBootstrap) return null;
        if (_editorBarTexts is null || module != _editorBarTextsModule) { _editorBarTexts = AreaGameBarTexts.LoadModule(module); _editorBarTextsModule = module; }
        if (!_editorBarTexts.FromGame) return null;
        AdoptSpellData();
        var key = ((GameSessionOwner?)editor.Draft, editor.Draft.Version.Revision, _spellData); // a new draft starts at the same revision
        if (_editorSpellEntryKey != key) { _editorSpellEntries.Clear(); _editorSpellEntryKey = key; }
        if (_editorSpellEntries.TryGetValue(spell, out var known)) return known;
        var data = _spellData?.Data;
        return _editorSpellEntries[spell] = AreaHoverDescriptions.SpellHint(spell, AreaHoverDescriptions.SpellRow(editor.Draft, data, spell), data, _editorBarTexts);
    }

    private void CloseCharacterEditor()
    {
        if (_editorPanel?.IsOpen != true) return;
        _editorPanel.CloseView();
    }

    /// <summary>The project's words of a press and the text the art look shows for it: the original's <c>charedit.mes</c> refusal (ARC-UI-078, as
    /// the in-game sheet's) or nothing for a success or a silent refusal; the diagnostic panel keeps the project's words.</summary>
    private (string Project, string? Art) EditorPress(string message, Arcanum.Session.SessionPointResult result, AreaSheetPage page, bool spend,
        Arcanum.Simulation.Character.CharacterStat? pressed = null)
    {
        _editorPressChanged = result.Disposition == GameSessionDisposition.Changed;
        return (message, _editorPanel is { ArtMode: true } && _sheetArtContent is { ArtReady: true } content
            ? AreaSheetRefusals.Message(content.Texts, page, spend, result, message, pressed) ?? string.Empty : null);
    }

    private (string, string?) EditorPress(AreaStatPress p, AreaSheetPage page, bool spend, Arcanum.Simulation.Character.CharacterStat? pressed) => EditorPress(p.Message, p.Result, page, spend, pressed);
    private (string, string?) EditorPress(AreaSkillPress p, AreaSheetPage page, bool spend) => EditorPress(p.Message, p.Result, page, spend);
    private (string, string?) EditorPress(AreaSpellPress p, AreaSheetPage page, bool spend) => EditorPress(p.Message, p.Result, page, spend);
    private (string, string?) EditorPress(AreaTechPress p, AreaSheetPage page, bool spend) => EditorPress(p.Message, p.Result, page, spend);

    /// <summary>ARC-UI-1792: a scheme press: no cost and no text (ALP5), so no refusal line; a refused one (the draft's own limit) is the project's word.</summary>
    private static (string, string?) EditorSchemePress(SessionSchemeResult result, int scheme) =>
        ($"scheme {scheme}: {(result.Disposition == GameSessionDisposition.Rejected ? "refused (" + result.Failure + ")" : result.Disposition.ToString())}", null);

    /// <summary>The draft hero's portrait for the sheet's slot (the stored portrait's small image), or null when it did not read.</summary>
    private Texture2D? EditorPortrait(int portrait)
    {
        LoadPortraits([portrait]);
        return PortraitTexture(portrait);
    }

    /// <summary>One + or − press of the editor: the draft changes (and the press is recorded) or the refusal is the message. In the art look the
    /// refusal's text is the original's type-4 message in the bottom message window (ARC-UI-3120, ledger CHW8, ML4), as the in-game sheet's.</summary>
    private void PressEditor(Func<AreaCreationEditor, (string Project, string? Art)> press, string what)
    {
        if (_mainMenu is not { Window: AreaMenuWindow.CharacterEditor, QuitPending: false, Editor: { Disposed: false } editor }) return;
        _editorPressChanged = false;
        var (message, art) = press(editor);
        _mainMenu.Notice = null;
        GD.Print($"ARC-UI-034 editor {what}: {message} presses={editor.Creation.Presses.Count} unspent={editor.Draft.QueryHeroExperience()?.UnspentPoints}");
        // The art look re-renders the menu (its note line goes); the refusal is posted after the redraw, so the redraw's hover text does not take its place; the project's words stay on the panel (the self-tests').
        if (_editorPanel!.ArtMode) RenderMainMenu(); else RenderCharacterEditor();
        _editorPanel!.ShowSkillMessage(message, art);
        if (_editorPressChanged && _editorPanel.ArtMode) MenuBlank();
    }

    /// <summary>ARC-UI-3155: the last press changed the draft (a success, not a refusal); read by <see cref="PressEditor"/> after the press.</summary>
    private bool _editorPressChanged;
}
