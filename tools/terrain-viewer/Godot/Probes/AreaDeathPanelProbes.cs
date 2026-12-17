using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaDeathPanel"/>; kept out of the player's game.</summary>
internal static class AreaDeathPanelProbes
{
    internal static string QuestionForSelfTest(this AreaDeathPanel self) => self._box.Visible ? self._question.Text : "";

    internal static string SaveForSelfTest(this AreaDeathPanel self) => self._box.Visible ? self._save.Text : "";

    internal static string NoticeForSelfTest(this AreaDeathPanel self) => self._box.Visible ? self._notice.Text : "";

    internal static IReadOnlyList<string> ButtonsForSelfTest(this AreaDeathPanel self) => self._box.Visible ? self._box.FindChildren("*", nameof(Button), owned: false).OfType<Button>().Select(button => button.Text).ToArray() : [];

    /// <summary>Emits the real button's pressed signal (the wiring a click goes through).</summary>
    internal static void PressForSelfTest(this AreaDeathPanel self, bool yes) => ((Button)self._box.FindChild(yes ? "Yes" : "No", owned: false)!).EmitSignal(BaseButton.SignalName.Pressed);

    internal static Vector2? ButtonCentreForSelfTest(this AreaDeathPanel self, bool yes) => self._dialog.Visible ? self._dialog.ButtonCentreForSelfTest(yes)
        : self._box.Visible && self._box.FindChild(yes ? "Yes" : "No", owned: false) is Button button ? button.GetGlobalRect().GetCenter() : null;

    internal static Vector2I? PictureSizeForSelfTest(this AreaDeathPanel self) => self._picture.Texture is { } texture ? new(texture.GetWidth(), texture.GetHeight()) : null;
}
