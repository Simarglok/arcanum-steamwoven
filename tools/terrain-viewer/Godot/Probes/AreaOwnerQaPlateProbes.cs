using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaOwnerQaPlate"/>; kept out of the player's game.</summary>
internal static class AreaOwnerQaPlateProbes
{
    internal static string TextForSelfTest(this AreaOwnerQaPlate self) => self._label.Text;

    internal static Control.MouseFilterEnum MouseFilterForSelfTest(this AreaOwnerQaPlate self) => self._panel.MouseFilter;
}
