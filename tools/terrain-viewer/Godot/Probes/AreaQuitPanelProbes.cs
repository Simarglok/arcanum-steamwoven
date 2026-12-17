using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaQuitPanel"/>; kept out of the player's game.</summary>
internal static class AreaQuitPanelProbes
{
    internal static string QuestionForSelfTest(this AreaQuitPanel self) => self._dialog.Visible ? self._dialog.TextForSelfTest() : self._box.Visible ? self._question.Text : "";
}
