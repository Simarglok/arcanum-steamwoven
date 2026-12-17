using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaMessagePopupView"/>; kept out of the player's game.</summary>
internal static class AreaMessagePopupViewProbes
{
    internal static (Texture2D? Image, Rect2 Rect) HoverPortraitForSelfTest(this AreaMessagePopupView self) => (self._portrait.Visible ? self._portrait.Texture : null, self._portrait.GetGlobalRect());
}
