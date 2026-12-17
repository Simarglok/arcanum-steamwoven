using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaLogbookPanel"/>; kept out of the player's game.</summary>
internal static class AreaLogbookPanelProbes
{
    internal static string TextForSelfTest(this AreaLogbookPanel self) => self._body.GetParsedText();

    /// <summary>The window as laid out: the book (the game windows' 800 × 400 at the screen's (0, 41), scaled) in the original look, else the list panel.</summary>
    internal static Rect2 PanelRectForSelfTest(this AreaLogbookPanel self) => self.ArtMode
        ? new Rect2(self._artView.GlobalPosition, new Vector2(AreaLogbookArtLayout.Window.Width, AreaLogbookArtLayout.Window.Height) * self._artView.Scale)
        : self._panel.GetGlobalRect();

    internal static Button LookToggleForSelfTest(this AreaLogbookPanel self) => self.ArtMode ? self._toDiagnostic : self._toOriginal;

    internal static bool ListShownForSelfTest(this AreaLogbookPanel self) => self._panel.Visible;
}
