using Arcanum.Presentation;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaWorldMapPanel"/>; kept out of the player's game.</summary>
internal static class AreaWorldMapPanelProbes
{
    internal static string MessageForSelfTest(this AreaWorldMapPanel self) => self._message.Text;

    /// <summary>ARC-MAGIC-1147 (TP6): whether the original look shows its Travel button now (hidden in a Teleportation cast's window).</summary>
    internal static bool TravelShownForSelfTest(this AreaWorldMapPanel self) => self._artView.TravelButtonShownForSelfTest();

    /// <summary>ARC-DEV-050: the area list and Teleport are shown (debug mode only).</summary>
    internal static bool DebugControlsShownForSelfTest(this AreaWorldMapPanel self) => self._areas.Visible && self._teleport.Visible;

    /// <summary>Selects an area in the list and presses Teleport, as a player does.</summary>
    internal static void TeleportForSelfTest(this AreaWorldMapPanel self, int area)
    {
        for (var i = 0; i < self._areas.ItemCount; i++)
            if ((int)self._areas.GetItemMetadata(i) == area) { self._areas.Select(i); break; }
        self._teleport.EmitSignal(BaseButton.SignalName.Pressed);
    }
}
