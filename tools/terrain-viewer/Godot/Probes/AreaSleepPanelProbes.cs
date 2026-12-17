using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSleepPanel"/>; kept out of the player's game.</summary>
internal static class AreaSleepPanelProbes
{
    internal static int ButtonCountForSelfTest(this AreaSleepPanel self) => self._labels.Count;

    internal static string ButtonTextForSelfTest(this AreaSleepPanel self, int button) => self._labels[button];

    internal static double FadeForSelfTest(this AreaSleepPanel self) => self._fade.Color.A;
}
