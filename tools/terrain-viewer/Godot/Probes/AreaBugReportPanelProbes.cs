using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaBugReportPanel"/>; kept out of the player's game.</summary>
internal static class AreaBugReportPanelProbes
{
    internal static bool CheckRowVisibleForSelfTest(this AreaBugReportPanel self) => self._checkRow.Visible;

    internal static void SetTextForSelfTest(this AreaBugReportPanel self, string text) => self._text.Text = text;

    internal static void PressSendForSelfTest(this AreaBugReportPanel self) => self._send.EmitSignal(BaseButton.SignalName.Pressed);

    internal static Rect2 PanelRectForSelfTest(this AreaBugReportPanel self) => self._panel.GetRect();
}
