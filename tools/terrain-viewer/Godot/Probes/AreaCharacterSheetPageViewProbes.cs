using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaCharacterSheetPageView"/>; kept out of the player's game.</summary>
internal static class AreaCharacterSheetPageViewProbes
{
    internal static AreaSheetTab ShownForSelfTest(this AreaCharacterSheetPageView self) => self._page == AreaCharacterSheetPageView.Page.Skills ? AreaSheetTab.Skills : AreaSheetTab.Tech;

    internal static Vector2 PointForSelfTest(this AreaCharacterSheetPageView self, double x, double y) => self.GetGlobalTransform() * new Vector2((float)x, (float)y);

    internal static bool KitSheetShownForSelfTest(this AreaCharacterSheetPageView self) => self._kitSheet.Shown;
}
