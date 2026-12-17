using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaOwnerQaPanel"/>; kept out of the player's game.</summary>
internal static class AreaOwnerQaPanelProbes
{
    internal static int RowCountForSelfTest(this AreaOwnerQaPanel self) => self._list.ItemCount;

    internal static string RowTextForSelfTest(this AreaOwnerQaPanel self, int index) => self._list.GetItemText(index);

    internal static string NoticeForSelfTest(this AreaOwnerQaPanel self) => self._notice.Text;

    internal static string DetailForSelfTest(this AreaOwnerQaPanel self) => self._detail.Text;

    internal static Rect2 PanelRectForSelfTest(this AreaOwnerQaPanel self) => self._panel.GetRect();

    internal static void SetNoteForSelfTest(this AreaOwnerQaPanel self, string text) => self._note.Text = text;

    internal static void ChooseRowForSelfTest(this AreaOwnerQaPanel self, int index) => self._list.EmitSignal(ItemList.SignalName.ItemSelected, (long)index);

    internal static void PressForSelfTest(this AreaOwnerQaPanel self, string name)
    {
        var button = name switch { "same" => self._same, "differs" => self._differs, "cannot-test" => self._cannot, "next" => self._next, "send" => self._send, "close" => self._close,
            "open" => self._open, "section" => self._section, "answered" => self._answered, "reopen" => self._reopen, _ => self._all };
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }
}
