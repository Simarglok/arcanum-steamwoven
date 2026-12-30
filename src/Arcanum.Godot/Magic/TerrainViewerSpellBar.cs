using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-053: the original's spell pane in the bottom strip (docs/world/spell-cast-host.md#the-spell-pane-in-the-bottom-strip-arc-ui-053;
// ledger SPN1–SPN6). While the bars show and the spell pane is open (M or the Spells button) and holds the message window (ML8), the
// window draws bar mode 1: the background art 8, a college button for each college the hero has a rank in, and the selected college's
// known spells as icon buttons. A college is selected on its button's press (0x54BE1F) and its spells replace the old college's (0x550C60);
// a spell is activated on the release over its button (0x54BAF5: the latest recent action first, then 0x57BC70); a right press on a spell
// starts the hotkey drag (ARC-UI-027); the pointer entering a button writes its college's or spell's name in the mode's text area (0x550860,
// 0x5507E0). The selection starts on college 0 with the program and is saved with the game (0x54A1C4, 0x54A252; ARC-MAGIC-5785); a new
// game keeps the one the program has, as the original's reset 0x549F00 does. Without the bars or the pane's art the diagnostic pane lists the spells as before; the weapon's pane is the strip's mode 8 since ARC-UI-2304 (TerrainViewerWeaponBar.cs).
public partial class TerrainViewerApp
{
    private protected AreaSpellBarView? _spellBarView;
    // The selected college (0x64C530): the original's interface init sets it to 0.
    private protected int _spellCollege;
    private ObjectMark? _spellCollegeSession;
    private (ObjectMark Session, GameSessionVersion Version, int College, object? Data)? _spellBarShown;
    private protected int _spellBarPressesForSelfTest;

    /// <summary>ARC-MAGIC-5785, per frame and before a save: a loaded session's saved college becomes the chosen one (0x54A220); a new session has none
    /// and keeps the program's (0x549F00 does not touch it). The choice is handed to the session, so a save holds it.</summary>
    private void SyncSpellCollege()
    {
        // No session between two maps of a transfer: the carried session comes back as the same one.
        if (_areaSession is not { } session) return;
        if (!ReferenceEquals(_spellCollegeSession, ObjectMark.Of(session)))
        {
            _spellCollegeSession = ObjectMark.Of(session);
            if (session.QuerySpellCollege() is { } saved) _spellCollege = saved;
        }
        session.RecordSpellCollege(_spellCollege);
    }

    /// <summary>Per frame while the bars show (after the hotkey bar, whose art the pane shares): the view on the bottom strip, shown in bar
    /// mode 1, redrawn when the session, the selection or the spell data changed.</summary>
    private void SyncSpellBar()
    {
        if (_gameBarPanel is null || _areaSession is not { } session) return;
        var art = SpellListInStrip;
        if (_spellPane is not null) _spellPane.ListInStrip = art;
        if (_spellBarView is null)
        {
            _spellBarView = new AreaSpellBarView { Visible = false };
            // Under the message window's drawing: a hover's name is written over the mode's background (0x5509C0).
            _gameBarPanel.AddPartUnderMessageLog(_spellBarView);
            _spellBarView.CollegePressed += SpellBarCollegePressed;
            _spellBarView.CollegeReleased += (_, over) => { if (over) PlayBarSound(AreaGameBarLayout.ReleaseSound, "spell pane college"); };
            _spellBarView.SpellPressed += _ => PlayBarSound(AreaGameBarLayout.PressSound, "spell pane spell");
            _spellBarView.SpellReleased += SpellBarSpellReleased;
            _spellBarView.SpellRightPressed += HotkeyPaneDrag;
            _spellBarView.Entered += SpellBarEntered;
        }
        var shown = art && _spellPane?.Shown == true && _messageLog.PaneMode && _itemPaneItem is null;
        if (_spellBarView.Visible != shown) _spellBarView.Visible = shown;
        if (!shown) return;
        var stamp = (ObjectMark.Of(session), session.Version, _spellCollege, (object?)_spellData?.Data);
        if (_spellBarShown == stamp) return;
        _spellBarShown = stamp;
        _spellBarView.Bind(SpellBarLook(session));
    }

    /// <summary>Whether the bottom strip draws the spell list: the bars show and the pane's art read.</summary>
    private bool SpellListInStrip => _gameBarPanel is { Visible: true } && Art(SpellPaneRules.BackgroundArt) is not null;

    /// <summary>The bars went away: the diagnostic pane lists the spells again.</summary>
    private void HideSpellBar()
    {
        if (_spellPane is not null) _spellPane.ListInStrip = false;
        if (_spellBarView is not null) _spellBarView.Visible = false;
    }

    private AreaSpellBarLook SpellBarLook(GameSessionOwner session)
    {
        var ranks = session.QueryHeroSpellBook()?.Ranks.ToArray() ?? new int[SpellPaneRules.Colleges];
        var colleges = SpellPaneRules.ShownColleges(ranks)
            .Select(college => new AreaSpellBarButton(college, SpellPaneRules.CollegeButtonArt(college) is { } number ? Art(number) : null, college == _spellCollege))
            .ToArray();
        var spells = SpellPaneRules.ShownSpells(ranks, _spellCollege)
            .Select(spell => new AreaSpellBarButton(spell, HotkeyBarRules.SpellIcon(spell) is { } number ? Art(number) : null)).ToArray();
        return new(First(Art(SpellPaneRules.BackgroundArt)), colleges, spells);
    }

    /// <summary>0x54BE1F: a college's press selects it; its spells replace the old college's.</summary>
    private void SpellBarCollegePressed(int college)
    {
        PlayBarSound(AreaGameBarLayout.PressSound, "spell pane college");
        _spellBarPressesForSelfTest++;
        ChooseSpellCollege(college);
    }

    // The choice alone, for a press on the button and for the pad.
    private void ChooseSpellCollege(int college)
    {
        if (_spellCollege == college || AnotherHasTheTurn) return; // GB12
        _spellCollege = college;
        _spellBarShown = null;
    }

    /// <summary>0x54BAF5: the release over a spell's button activates it, the latest recent action first.</summary>
    private protected void SpellBarSpellReleased(int spell, bool over)
    {
        // ARC-UI-2024 (DB2): consumed without effect while the dialog's hook is set.
        if (!over || ConversationOpen) return;
        PlayBarSound(AreaGameBarLayout.ReleaseSound, "spell pane spell");
        _spellBarPressesForSelfTest++;
        if (!AnotherHasTheTurn) PressPaneSpell(spell); // GB12
        RefreshAreaStatus();
    }

    /// <summary>The pointer entered a button (0x550860 for a college, 0x5507E0 for a spell): in the spells mode only the name, in the
    /// mode's text area (0x5509C0). Leaving keeps it (0x550720 acts in the message mode only).</summary>
    private void SpellBarEntered(bool college, int number)
    {
        if (!_messageLog.PaneMode || AnotherHasTheTurn) return;
        AdoptSpellData();
        var data = _spellData?.Data;
        var name = college ? AreaSpellsPage.CollegeName(data, number) : AreaSpellsPage.SpellName(data, number);
        if (_messageLog.ShowPaneName(SpellPaneRules.BarMode, name)) _gameBarPanel?.MessageLog.Render();
    }
}
