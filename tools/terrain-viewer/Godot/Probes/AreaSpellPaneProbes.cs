using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSpellPane"/>; kept out of the player's game.</summary>
internal static class AreaSpellPaneProbes
{
    internal static bool DrawnForSelfTest(this AreaSpellPane self) => self._panel.Visible;

    /// <summary>ARC-UI-2604 smoke: the pane's rectangle in window pixels.</summary>
    internal static Rect2 PanelRectForSelfTest(this AreaSpellPane self) => self._panel.GetGlobalRect();

    /// <summary>ARC-UI-027 smoke: the centre of the shown button of <paramref name="spell"/> (null when none shows).</summary>
    internal static Vector2? SpellButtonCentreForSelfTest(this AreaSpellPane self, int spell)
    {
        var index = self._shown.Select((choice, i) => (choice, i)).FirstOrDefault(pair => pair.choice.Spell == spell, (null!, -1)).Item2;
        return self._weaponShown is { Open: true } || self._listInStrip || index < 0 || index >= self._buttons.GetChildCount() ? null : ((Control)self._buttons.GetChild(index)).GetGlobalRect().GetCenter();
    }
}
