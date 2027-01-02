using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-007: the character sheet of the session's hero in crash-site-area (exterior, cave and map mode). The original
// Character sheet key (C, logical key down) opens it from the world, as the original's in-game key handler calls
// charedit_open for the local PC in active mode; C again, Escape or a controller cancel closes it. Like the inventory window
// it is modal (gate closed, clock paused, a walk stopped: the original interrupts the PC's animation when it opens). It opens
// only with a hero (--hero) and not for a dead hero. ARC-UI-009: the sheet opens the hero's character editor in the session
// (its floor, as the original's open takes its snapshot) and closes it on close; the skills page's + and − spend and refund
// through the session's point pool. ARC-MAGIC-008: the spells page's college tabs, + and − learn and unlearn spell ranks through
// the same pool (the spell book's lane); the shown college is kept between opens, as the original keeps it. ARC-UI-034: the stats
// page's + and − (hit points, fatigue, the eight primary stats) through the same pool (ledger CP3, CP4). Tech disciplines have no
// buttons yet.
public partial class TerrainViewerApp
{
    private protected AreaCharacterSheetPanel? _sheetPanel;
    private protected Task<AreaSkillTextsLoad>? _skillTextsTask;
    private string? _skillTextsModule;
    private protected AreaSkillTextsLoad? _skillTexts;
    private readonly AreaSpellDataReader _spellReader = new();
    private protected Task<AreaSpellDataLoad>? _spellDataTask => _spellReader.FirstReading;
    private protected AreaSpellDataLoad? _spellData => _spellReader.Current;
    private int _sheetCollege;
    private protected string? _sheetStatus;
    private (ObjectMark Session, long Revision)? _sheetStamp;
    private protected bool SheetOpen => WindowOpen(InterfaceMode.Character);
    private protected bool SheetActive => _areaSession is not null && _readyMode == TerrainViewerMode.Area;

    // Which of the hero's worn items count as identified, for the resistance lines of its sheet.
    private protected Func<Arcanum.Simulation.Equipment.EquipmentSlot, bool> HeroWornIdentified(GameSessionOwner session) => _combatHost?.HeroIdentified(session) ?? AreaWornIdentity.Marked(session);

    private protected void OpenSheet()
    {
        if (!SheetActive || !WindowCanOpen(InterfaceMode.Character)) return;
        AdoptSkillTexts(); AdoptSpellData();
        var build = AreaCharacterSheet.Build(_areaSession!, HeroWornIdentified(_areaSession!));
        if (build.View is not { } view)
        {
            _sheetStatus = build.Refusal == AreaSheetRefusal.NoHero
                ? "no hero (start with --hero)" : "refused: the hero is dead";
            GD.Print($"ARC-UI-007 sheet refused={build.Refusal}");
            RefreshAreaStatus();
            return;
        }
        EnsureSheetPanel();
        ResetNpcSheet();
        AttachSheetArt(_sheetPanel!);
        _sheetPanel!.SetPortrait(SheetPortrait());
        // A quick key held across the window must not act on its release afterwards (its press predates the window).
        QuarantineWorld(); _quickKeys.Reset();
        OpenHeroSheet(view);
    }

    private void EnsureSheetPanel()
    {
        if (_sheetPanel is null)
        {
            _sheetPanel = new AreaCharacterSheetPanel(); AddChild(_sheetPanel);
            _sheetPanel.HolderView = InventoryHolderView;
            _sheetPanel.HeldStepAlternates = () => _areaSession?.Rules.Interface.HeldDegreeStepAlternates == true;
            _sheetPanel.HeldListPressRepeats = () => _areaSession?.Rules.Interface.HeldListPressRepeats == true;
            _sheetPanel.CloseRequested += EndSheet;
            _sheetPanel.CycleRequested += SheetCycle;
            _sheetPanel.SkillSpendRequested += row => PressSheet(AreaSheetPage.Skill, row, spend: true);
            _sheetPanel.SkillRefundRequested += row => PressSheet(AreaSheetPage.Skill, row, spend: false);
            _sheetPanel.CollegeSelected += SelectCollege;
            _sheetPanel.SchemeChosen += PressScheme;
            _sheetPanel.SpellLearnRequested += college => PressSheet(AreaSheetPage.Spell, college, spend: true);
            _sheetPanel.SpellUnlearnRequested += college => PressSheet(AreaSheetPage.Spell, college, spend: false);
            _sheetPanel.StatSpendRequested += row => PressSheet(AreaSheetPage.Stat, row, spend: true);
            _sheetPanel.StatRefundRequested += row => PressSheet(AreaSheetPage.Stat, row, spend: false);
            _sheetPanel.HoverTextRequested += SheetHover;
            _sheetPanel.HoverEntryRequested += SheetHoverEntry;
            _sheetPanel.SpellEntry = SheetSpellEntry;
            _sheetPanel.TechSpendRequested += discipline => PressSheet(AreaSheetPage.Tech, discipline, spend: true);
            _sheetPanel.TechRefundRequested += discipline => PressSheet(AreaSheetPage.Tech, discipline, spend: false);
            _sheetPanel.MessageRequested += text => PostMessage(AreaMessageEntry.Text(AreaMessageKind.Message, text), "sheet");
            _sheetPanel.SoundRequested += id => PlayBarSound(id, "sheet button");
        }
    }

    private void OpenHeroSheet(AreaCharacterSheetView view)
    {
        // The original's open takes the editor's snapshot (0x5597C0, CP1): the floor of every − until the sheet closes.
        var editor = _areaSession!.OpenHeroEditor();
        if (editor.Failure != GameSessionFailure.None) GD.Print($"ARC-UI-009 editor open refused={editor.Failure}");
        var (skills, spells, stats, tech) = (BuildSkillsPage(), BuildSpellsPage(), AreaStatsPage.Build(_areaSession!), AreaTechPage.Build(_areaSession!));
        if (!OpenWindowMode(InterfaceMode.Character, () => _sheetPanel!.Open(view, skills, spells, stats, tech, BuildSchemesPage()), () => { _sheetPanel!.CloseView(); ResetNpcSheet(); }))
        {
            _areaSession.CloseHeroEditor();
            return;
        }
        EndHeroFallForSheet();
        _sheetStamp = (ObjectMark.Of(_areaSession!), _areaSession!.Version.Revision); _sheetStatus = null;
        GD.Print($"ARC-UI-007 sheet open level={view.Level} unspent={view.UnspentPoints} next={view.ToNextLevel?.ToString() ?? "none"}");
        RefreshReadyStatus();
    }

    private void RetireSheet() { EndSheet(); _sheetStatus = null; }
    private protected void EndSheet()
    {
        if (_sheetPanel is null || !SheetOpen) return;
        GD.Print("ARC-UI-007 sheet closed");
        SheetHover(null);
        // Closing drops the floor: nothing bought so far can be refunded any more (owner rule 2026-10-20). The NPC sheet (ARC-UI-088) took no snapshot.
        if (_sheetNpc is null) _areaSession?.CloseHeroEditor();
        CloseWindowMode(InterfaceMode.Character); _sheetStamp = null;
        QuarantineWorld(); RefreshReadyStatus();
    }

    /// <summary>The points given so far are kept, as when the sheet closes and opens again.</summary>
    private void KeepSheetPoints() { if (SheetOpen && _sheetNpc is null && _areaSession is { } session) { session.CloseHeroEditor(); session.OpenHeroEditor(); _sheetStamp = null; SyncAreaSheet(); } }

    /// <summary>Per frame while open: a changed or replaced session rebuilds the sheet; a session that can no longer show it
    /// (gone, or its hero died) closes it.</summary>
    private protected void SyncAreaSheet()
    {
        TakeDialogNpcSheet();
        if (!SheetOpen) return;
        if (!SheetActive) { EndSheet(); return; }
        // ARC-UI-088: the NPC's sheet is a snapshot of the talk's moment; the session's changes do not rebuild it, but a hero who died under it closes it.
        if (_sheetNpc is not null)
        {
            if (_areaSession!.QueryHeroLife() is not { Status.IsDead: false }) EndSheet();
            return;
        }
        var stamp = (ObjectMark.Of(_areaSession!), _areaSession!.Version.Revision);
        if (Equals(stamp, _sheetStamp)) return;
        _sheetStamp = stamp;
        if (AreaCharacterSheet.Build(_areaSession!, HeroWornIdentified(_areaSession!)).View is { } view)
        {
            // Defensive: the open sheet owns every key, so no quick load or map change replaces the session under it; should a
            // session's editor be closed anyway, the open sheet opens it again.
            if (!_areaSession!.HeroEditorOpen) _areaSession.OpenHeroEditor();
            _sheetPanel!.Render(view, BuildSkillsPage(), BuildSpellsPage(), AreaStatsPage.Build(_areaSession!), AreaTechPage.Build(_areaSession!), BuildSchemesPage());
        }
        else EndSheet();
    }

    /// <summary>Starts loading the skill texts for this module once; a reload, the cave or a map transfer reuses them.</summary>
    private void BindAreaSkillTexts(TerrainViewerArguments arguments)
    {
        if (_skillTextsModule == arguments.ModulePath) return;
        _skillTextsModule = arguments.ModulePath; _skillTexts = null;
        var module = arguments.ModulePath;
        _skillTextsTask = Task.Run(() => AreaSkillsPage.LoadTexts(module));
    }

    private protected void AdoptSkillTexts()
    {
        if (_skillTexts is not null || _skillTextsTask is not { IsCompleted: true } task) return;
        _skillTexts = task.IsCompletedSuccessfully ? task.Result
            : new(AreaSkillTextsStatus.TextsFailed, null, "load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _skillTextsTask = null;
        GD.Print($"ARC-UI-009 skill texts status={_skillTexts.Status} detail={_skillTexts.Detail}");
    }

    private protected AreaSkillsPageView? BuildSkillsPage() => AreaSkillsPage.Build(_areaSession!, _skillTexts?.Texts, AreaHoverIndex.TextProfile);

    /// <summary>Starts loading the spell data for this module once, as the skill texts, under the data rules of the rules in force.</summary>
    private void BindAreaSpellData(TerrainViewerArguments arguments) => _spellReader.Bind(arguments.ModulePath, _scene.ActiveRules.Data);

    private protected void AdoptSpellData()
    {
        if (_spellReader.Take(_scene.ActiveRules.Data) is { } load) GD.Print($"ARC-MAGIC-008 spell data status={load.Status} detail={load.Detail} {load.EyeCandyDetail}");
    }

    private protected AreaSpellsPageView? BuildSpellsPage() => AreaSpellsPage.Build(_areaSession!, _spellData?.Data, _sheetCollege);

    /// <summary>ARC-UI-1742: the hero's scheme page (null without the name files, so without the original look).</summary>
    private protected AreaSchemesPageView? BuildSchemesPage() =>
        _sheetArtContent is { ArtReady: true } content && _areaSession is { } session ? AreaSchemesPage.BuildForHero(session, content.Texts) : null;

    /// <summary>ARC-UI-1742: the NPC sheet's scheme page: the NPC's own scheme named, the list read-only (mode 2, ledger ALP7).</summary>
    private protected AreaSchemesPageView? NpcSchemes() =>
        _sheetArtContent is { ArtReady: true } content && _sheetNpc is { } npc ? AreaSchemesPage.Build(content.Texts, npc.AutoLevelScheme) : null;

    /// <summary>ARC-UI-1742: a row of the scheme page: the hero's auto-level scheme becomes that scheme (0x4A6D90, ledger ALP5); nothing is bought now.</summary>
    private void PressScheme(int scheme)
    {
        if (!SheetOpen || !SheetActive || _sheetNpc is not null) return;
        var result = AreaSchemesPage.Choose(_areaSession!, scheme);
        GD.Print($"ARC-UI-1742 scheme choose scheme={scheme} disposition={result.Disposition} failure={result.Failure}");
        SyncAreaSheet();
    }

    /// <summary>A college tab press shows that college's spells.</summary>
    private void SelectCollege(int college)
    {
        if (!SheetOpen || !SheetActive || college is < 0 or >= AreaSpellsPage.Colleges) return;
        AdoptSpellData();
        _sheetCollege = college;
        if (_sheetNpc is { } npc) { _sheetPanel!.Render(npc.View, npc.Skills, NpcSpells(), npc.Stats, npc.Tech, NpcSchemes()); return; }
        if (AreaCharacterSheet.Build(_areaSession!, HeroWornIdentified(_areaSession!)).View is { } view) _sheetPanel!.Render(view, BuildSkillsPage(), BuildSpellsPage(), AreaStatsPage.Build(_areaSession!), AreaTechPage.Build(_areaSession!), BuildSchemesPage());
    }

    /// <summary>A + or − press on a page of the hero's sheet: one call of the session's point pool, its message, and the sheet rebuilt at once.</summary>
    private protected void PressSheet(AreaSheetPage page, int row, bool spend)
    {
        if (!SheetOpen || !SheetActive || _sheetNpc is not null) return;
        if (page == AreaSheetPage.Spell) AdoptSpellData();
        var press = ViewerSheetPress.Do(_areaSession!, page, row, spend, _spellData?.Data);
        _sheetPanel!.ShowSkillMessage(press.Message, SheetPressText(page, spend, press.Result, press.Message, press.Stat));
        if (press.Changed) SheetHover(null); // a step taken clears the text (0x550720); it comes back with the pointer's next rest
        GD.Print(press.Log);
        SyncAreaSheet();
    }

    /// <summary>The original Character sheet key (C) acts on its logical key down while an area session exists. Returns true
    /// when the key belongs to it, so it is not reported as a reserved, unimplemented original key.</summary>
    private bool RouteSheetKey(WorldKeyDecision decision)
    {
        if (!SheetActive || decision.Key != WorldKey.C) return false;
        if (!decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _sheetStatus = "C ignored: palette, dialog, window or UI focus owns input"; RefreshAreaStatus(); return true; }
        OpenSheet();
        return true;
    }

    /// <summary>While the sheet is open it owns every key: C and Escape close it on a fresh press.</summary>
    private void HandleSheetKey(InputEventKey key)
    {
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (key.Pressed && !key.Echo && routed == Key.C && !CharacterKeySilenced(key, routed)) EndSheet();
    }

    private void HandleSheetPulse(IntentFrame intent)
    {
        if (intent.Cancel) EndSheet();
        else if (intent.Confirm) _sheetPanel!.Confirm();
    }

    private string AreaSheetStatus() => !SheetActive ? "" : SheetOpen ? " | character sheet open: C closes"
        : " | C character sheet" + (_sheetStatus is null ? "" : ": " + _sheetStatus);
}
