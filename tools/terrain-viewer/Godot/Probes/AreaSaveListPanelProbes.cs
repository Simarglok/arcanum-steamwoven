using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSaveListPanel"/>; kept out of the player's game.</summary>
internal static class AreaSaveListPanelProbes
{
    /// <summary>ARC-UI-3503: the button's hint the message window shows now ("" none).</summary>
    internal static string HintForSelfTest(this AreaSaveListPanel self) => self._art.Visible ? self._messageView.HoverTextForSelfTest() : "";

    /// <summary>The stored message (a failed load or save) the message window shows now, or null.</summary>
    internal static string? FailureForSelfTest(this AreaSaveListPanel self) => self._message.Log.Shown is { Stored: true } told ? told.Title : null;

    /// <summary>ARC-UI-2968: the notice as the original's look shows it (the dialog box's text while a question is open).</summary>
    internal static string ArtNoticeForSelfTest(this AreaSaveListPanel self) => !self._art.Visible ? "" : self._dialog.Visible ? self._dialog.TextForSelfTest() : self._noticeArt.Text;

    internal static IReadOnlyList<string> RowsForSelfTest(this AreaSaveListPanel self) => Enumerable.Range(0, self._rows.ItemCount).Select(self._rows.GetItemText).ToArray();

    internal static bool PreviewShownForSelfTest(this AreaSaveListPanel self) => self._preview.Texture is not null;

    internal static string NoticeForSelfTest(this AreaSaveListPanel self) => self._notice.Text;
}
