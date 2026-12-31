using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCharacterSheetPanel"/>; kept out of the player's game.</summary>
internal static class AreaCharacterSheetPanelProbes
{
    /// <summary>The pointer has rested for <paramref name="milliseconds"/> since the motion just pushed (one poll finds the motion, the next one the rest), counted from the motion's own time and not from the clock (#6671), with no frame between (a frame can take the hover away). False when that is no rest yet, or none is waited for.</summary>
    internal static bool RestForSelfTest(this AreaCharacterSheetPanel self, long milliseconds = PointerRest.RestMilliseconds)
        => self._pointerRest.MovedAt is { } moved && (self.TellRest(moved) || self.TellRest(moved + milliseconds));

    /// <summary>ARC-UI-3035: the smoke shows the page of a tab as a click on the tab does.</summary>
    internal static void SelectTabForSelfTest(this AreaCharacterSheetPanel self, AreaSheetTab tab)
    { self._artView?.SelectTab(tab); self.ApplyTab(tab); }

    /// <summary>ARC-UI-147: the diagnostic panel is drawn (the editor's art look hides it).</summary>
    internal static bool PanelVisibleForSelfTest(this AreaCharacterSheetPanel self) => self._panel.Visible;

    internal static string TextForSelfTest(this AreaCharacterSheetPanel self) => self._body.Text;

    internal static Button SkillPlusForSelfTest(this AreaCharacterSheetPanel self, int row) => self._skillRows[row].Plus;

    internal static Button SkillMinusForSelfTest(this AreaCharacterSheetPanel self, int row) => self._skillRows[row].Minus;

    internal static string SkillTextForSelfTest(this AreaCharacterSheetPanel self, int row) => self._skillRows[row].Text.Text;

    internal static string SkillHintForSelfTest(this AreaCharacterSheetPanel self, int row) => AreaArtTip.Get(self._skillRows[row].Text);

    internal static string SkillMessageForSelfTest(this AreaCharacterSheetPanel self) => self._skillMessage.Text;

    internal static Button CollegeTabForSelfTest(this AreaCharacterSheetPanel self, int college) => self._collegeTabs[college];

    internal static string SpellTextForSelfTest(this AreaCharacterSheetPanel self, int rank) => self._spellRows[rank].Text;

    internal static string SpellHintForSelfTest(this AreaCharacterSheetPanel self, int rank) => AreaArtTip.Get(self._spellRows[rank]);

    internal static Button TechPlusForSelfTest(this AreaCharacterSheetPanel self, int discipline) => self._techRows[discipline].Plus;

    internal static Button TechMinusForSelfTest(this AreaCharacterSheetPanel self, int discipline) => self._techRows[discipline].Minus;

    internal static string TechTextForSelfTest(this AreaCharacterSheetPanel self, int discipline) => self._techRows[discipline].Text.Text;

    internal static Button StatPlusForSelfTest(this AreaCharacterSheetPanel self, int row) => self._statRows[row].Plus;

    internal static Button StatMinusForSelfTest(this AreaCharacterSheetPanel self, int row) => self._statRows[row].Minus;

    internal static string StatTextForSelfTest(this AreaCharacterSheetPanel self, int row) => self._statRows[row].Text.Text;
}
