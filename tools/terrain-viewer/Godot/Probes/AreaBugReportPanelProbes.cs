using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaBugReportPanel"/>; kept out of the player's game.</summary>
internal static class AreaBugReportPanelProbes
{
    internal static bool CheckRowVisibleForSelfTest(this AreaBugReportPanel self) => self._checkRow.Visible;

    internal static void SetTextForSelfTest(this AreaBugReportPanel self, string text) => self._text.Text = text;

    internal static void PressSendForSelfTest(this AreaBugReportPanel self) => self._send.EmitSignal(BaseButton.SignalName.Pressed);

    /// <summary>ARC-DEV-7041: presses Copy short text and gives what would go to the clipboard, which stays as it is.</summary>
    internal static string CopyShortForSelfTest(this AreaBugReportPanel self)
    {
        var (real, copied) = (self.CopyText, "");
        self.CopyText = text => copied = text;
        try { self._copy.EmitSignal(BaseButton.SignalName.Pressed); }
        finally { self.CopyText = real; }
        return self._copy.Visible ? copied : "";
    }

    internal static Rect2 PanelRectForSelfTest(this AreaBugReportPanel self) => self._panel.GetRect();
}
