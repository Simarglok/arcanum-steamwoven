using Arcanum.Presentation;
using Godot;
using System.Diagnostics;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="PerfOverlayPanel"/>; kept out of the player's game.</summary>
internal static class PerfOverlayPanelProbes
{
    internal static string TextForSelfTest(this PerfOverlayPanel self) => self._label.Text;

    internal static Rect2 RectForSelfTest(this PerfOverlayPanel self) => self._panel.GetGlobalRect();

    internal static bool TakesNoPointerForSelfTest(this PerfOverlayPanel self) => self._panel.MouseFilter == Control.MouseFilterEnum.Ignore && self._label.MouseFilter == Control.MouseFilterEnum.Ignore;
}
