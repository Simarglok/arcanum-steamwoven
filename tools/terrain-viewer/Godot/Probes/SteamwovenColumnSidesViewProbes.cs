using Arcanum.Presentation.Steamwoven;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="SteamwovenColumnSidesView"/>; kept out of the player's game.</summary>
internal static class SteamwovenColumnSidesViewProbes
{
    /// <summary>For the self-test: the black rectangles now drawn.</summary>
    internal static IReadOnlyList<PixelRect> BlackForSelfTest(this SteamwovenColumnSidesView self) => self.Visible ? self._black : [];
}
