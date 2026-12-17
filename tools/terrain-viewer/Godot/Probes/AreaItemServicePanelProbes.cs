using Arcanum.Presentation;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaItemServicePanel"/>; kept out of the player's game.</summary>
internal static class AreaItemServicePanelProbes
{
    internal static Rect2 WindowRectForSelfTest(this AreaItemServicePanel self) => self._panel.GetGlobalRect();

    internal static IReadOnlyList<Button> ButtonsForSelfTest(this AreaItemServicePanel self) => self._buttons;

    internal static string MessageForSelfTest(this AreaItemServicePanel self) => self._message.Text;
}
