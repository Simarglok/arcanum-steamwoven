using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCharacterSheetSchemesView"/>; kept out of the player's game.</summary>
internal static class AreaCharacterSheetSchemesViewProbes
{
    internal static Vector2 PointForSelfTest(this AreaCharacterSheetSchemesView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    internal static bool KitSheetShownForSelfTest(this AreaCharacterSheetSchemesView self) => self._kitSheet.Shown;
}
