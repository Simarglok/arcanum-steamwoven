using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaBarterPanel"/>; kept out of the player's game.</summary>
internal static class AreaBarterPanelProbes
{
    internal static IReadOnlyList<Button> SellButtonsForSelfTest(this AreaBarterPanel self) => self._sellButtons;

    internal static IReadOnlyList<Button> BuyButtonsForSelfTest(this AreaBarterPanel self) => self._buyButtons;

    internal static string MessageForSelfTest(this AreaBarterPanel self) => self._message.Text;

    internal static Rect2 WindowRectForSelfTest(this AreaBarterPanel self) => self._panel.GetGlobalRect();
}
