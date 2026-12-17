using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCharacterSheetSpellsView"/>; kept out of the player's game.</summary>
internal static class AreaCharacterSheetSpellsViewProbes
{
    internal static Vector2 PointForSelfTest(this AreaCharacterSheetSpellsView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    internal static bool KitSheetShownForSelfTest(this AreaCharacterSheetSpellsView self) => self._kitSheet.Shown;
}
