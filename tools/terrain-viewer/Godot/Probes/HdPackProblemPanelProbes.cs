using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="HdPackProblemPanel"/>; kept out of the player's game.</summary>
internal static class HdPackProblemPanelProbes
{
    internal static string MessageForSelfTest(this HdPackProblemPanel self) => self._message.Text;

    internal static void PressContinueForSelfTest(this HdPackProblemPanel self) => self._continue.EmitSignal(BaseButton.SignalName.Pressed);

    internal static void PressCloseGameForSelfTest(this HdPackProblemPanel self) => self._close.EmitSignal(BaseButton.SignalName.Pressed);
}
